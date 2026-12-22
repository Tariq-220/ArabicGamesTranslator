// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.Json;
using System.Runtime.CompilerServices;
using GameTranslator.Core;

namespace GameTranslator.Translation;

/// <summary>Local, game-scoped memory shared by providers, with separate dialogue and UI caches.</summary>
public sealed class SessionTranslationMemory(ITextTranslator primary, TranslationCache memory,
    IReadOnlyList<TranslationCache> previous, ITextTranslator? local = null,
    Func<string,string?>? shared = null, Action<string,string>? contribute = null) : ITextTranslator
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,byte> freshCandidates=new(StringComparer.Ordinal);

    /// <summary>Only an actual, newly presented dialogue result from the primary engine is eligible.</summary>
    public void AcceptShownDialogue(string source,string arabic)
    {
        if(contribute is not null&&freshCandidates.TryRemove(ArabicOutputQuality.DialogueInput(source),out _))contribute(source,arabic);
    }

    public void ResetContributionCandidates()=>freshCandidates.Clear();

    public bool SupportsStyledAreas => primary.SupportsStyledAreas;
    public bool SupportsConcurrentAreas => primary.SupportsConcurrentAreas;
    public bool BatchesTransport => primary.BatchesTransport;
    public int PreferredBatchSize => primary.PreferredBatchSize;

    private readonly Lazy<TranslationCache> areaMemory=new(()=>memory.ForIndependentArea());
    private readonly Lazy<TranslationCache[]> previousAreaMemory=new(()=>previous.Select(cache=>cache.ForIndependentArea()).ToArray());

    public ITextTranslator ForIndependentArea() => new SessionTranslationMemory(primary.ForIndependentArea(),
        areaMemory.Value, previousAreaMemory.Value, local);

    /// <summary>Plain UI cache only: no provider, no dialogue fallback, no flattening styled source icons.</summary>
    public string? ReadSavedIndependentArea(string game,string source)
    {
        if(StyledAreaText.IsStyled(source))return null;
        if(areaMemory.Value.TryGet(source,out var cached))return PresentSaved(game,source,cached);
        foreach(var cache in previousAreaMemory.Value)
            if(cache.TryGet(source,out cached))return PresentSaved(game,source,cached);
        return null;
    }

    public void PrepareQueued(string text,CancellationToken token=default)
    {
        if(!token.IsCancellationRequested&&!memory.TryGet(text,out _)&&FindPrevious(text) is null)
            primary.PrepareQueued(text,token);
    }

    public async Task<string> TranslateAsync(string text, CancellationToken token = default) =>
        (await TranslateManyAsync([text],token).ConfigureAwait(false))[0];

    public async Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<string> texts, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var result=new string[texts.Count];
        var missing=new List<int>();
        for(int i=0;i<texts.Count;i++)
        {
            var source=texts[i];
            if(!StyledAreaText.IsStyled(source)&&memory.TryGet(source,out var saved))result[i]=saved;
            else if(!StyledAreaText.IsStyled(source)&&FindPrevious(source) is {} prior)result[i]=prior;
            else missing.Add(i);
        }
        if(missing.Count==0)return result;
        var sources=missing.Select(i=>texts[i]).ToArray();
        IReadOnlyList<string> fresh;
        bool primarySucceeded=true;
        try { fresh=sources.Length==1?[await primary.TranslateAsync(sources[0],token).ConfigureAwait(false)]:
            await primary.TranslateManyAsync(sources,token).ConfigureAwait(false); }
        catch(TranslatorException error) when(local is not null&&!token.IsCancellationRequested&&
            sources.All(source=>!StyledAreaText.IsStyled(source))&&error.Status is
                TranslatorStatus.ServiceUnreachable or TranslatorStatus.ServiceBusy or TranslatorStatus.QuotaExceeded or TranslatorStatus.KeyRejected)
        {
            primarySucceeded=false;
            fresh=await local.TranslateManyAsync(sources,token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        if(fresh.Count!=sources.Length)throw new TranslatorException(TranslatorStatus.OutputRejected);
        for(int i=0;i<sources.Length;i++)
        {
            result[missing[i]]=fresh[i];
            if(!StyledAreaText.IsStyled(sources[i])){
                memory.Store(sources[i],fresh[i]);
                if(primarySucceeded&&contribute is not null&&ArabicOutputQuality.Accepts(sources[i],fresh[i]))
                {
                    if(freshCandidates.Count>=128)freshCandidates.Clear();
                    freshCandidates.TryAdd(ArabicOutputQuality.DialogueInput(sources[i]),0);
                }
            }
        }
        return result;
    }

    public string? ReadSavedDialogue(string game,string text)
    {
        var source=ArabicOutputQuality.DialogueInput(text);
        var cached=memory.TryGet(source,out var value)?value:FindPrevious(source);
        return cached is null?null:PresentSaved(game,text,cached);
    }

    private static string? PresentSaved(string game,string text,string cached)
    {
        var original=DialogueProfile.Arabic(text,cached,game);
        var corrected=CommunityCorrections.Improve(game,text,original);
        if(ArabicRegister.NeedsRephrase(text,corrected)&&!ArabicRegister.NeedsRephrase(text,original))corrected=original;
        var result=ArabicRepetition.Normalize(text,ArabicRegister.Normalize(ArabicGameNames.Localize(text,corrected)));
        return ArabicOutputQuality.Accepts(text,result)?result:null;
    }

    private static readonly ConditionalWeakTable<TranslationCache, Lazy<int>> PersonalImports = new();

    public static void LoadPersonalMemory(string game,TranslationCache cache)
    {
        _=PersonalImports.GetValue(cache,_=>new Lazy<int>(()=>
        {
            try
            {
                using var stream=typeof(SessionTranslationMemory).Assembly.GetManifestResourceStream("dex-private-memory.jsonl");
                if(stream is null||stream.Length>4_000_000)return 0;
                using var reader=new StreamReader(stream);
                var pairs=new Dictionary<string,string>(StringComparer.Ordinal);
                ReadHistory(reader,CommunityCorrections.GameKey(game),pairs);
                return cache.ImportMissing(pairs);
            }
            catch(IOException){return 0;}
            catch(UnauthorizedAccessException){return 0;}
        })).Value;
    }

    public static int ImportDialogueHistory(string path,string game,TranslationCache cache)
    {
        var pairs=new Dictionary<string,string>(StringComparer.Ordinal);
        var selectedGame=CommunityCorrections.GameKey(game);
        foreach(var file in new[]{path+".previous",path})
        {
            if(!File.Exists(file))continue;
            using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(stream.Length>12_000_000)continue;
            using var reader=new StreamReader(stream);
            ReadHistory(reader,selectedGame,pairs);
        }
        return cache.ImportMissing(pairs);
    }

    private static void ReadHistory(TextReader reader,string selectedGame,Dictionary<string,string> pairs)
    {
        while(reader.ReadLine() is {} line)
        {
            if(line.Length>32_000)continue;
            try
            {
                using var document=JsonDocument.Parse(line);
                var row=document.RootElement;
                if(row.ValueKind!=JsonValueKind.Object)continue;
                bool phone=row.TryGetProperty("id",out var id)&&id.ValueKind==JsonValueKind.Number
                    &&row.TryGetProperty("mode",out _)&&!row.TryGetProperty("type",out _);
                string? entryGame, source, arabic;
                if(phone)
                {
                    if(ReadString(row,"mode")!="subtitles"||string.IsNullOrWhiteSpace(ReadString(row,"engine"))
                       ||row.TryGetProperty("reported",out var reported)&&reported.ValueKind==JsonValueKind.True
                       ||row.TryGetProperty("rating",out var rating)&&rating.ValueKind==JsonValueKind.Number&&rating.TryGetInt32(out int stars)&&stars<0
                       ||!string.IsNullOrWhiteSpace(ReadString(row,"quality_warning")))continue;
                    (entryGame,source,arabic)=(ReadString(row,"game"),ReadString(row,"source"),ReadString(row,"arabic"));
                }
                else
                {
                    var entry=row.Deserialize<ComparisonEntry>();
                    if(entry is not { Method:"engine_or_cache" or "reviewed_dictionary" }
                       ||!string.IsNullOrEmpty(entry.AreaId)||!string.IsNullOrWhiteSpace(entry.Error))continue;
                    (entryGame,source,arabic)=(entry.Game,entry.English,entry.Arabic);
                }
                if(entryGame is null||CommunityCorrections.GameKey(entryGame)!=selectedGame
                   ||source is not {Length:>0 and <=2000}||arabic is not {Length:>0 and <=3000})continue;
                pairs[ArabicOutputQuality.DialogueInput(source)]=arabic;
            }
            catch(JsonException){}
        }
    }

    private static string? ReadString(JsonElement row,string name) =>
        row.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;

    private string? FindPrevious(string source)
    {
        foreach(var cache in previous)
            if(cache.TryGet(source,out var value))return value;
        return shared?.Invoke(source);
    }
}
