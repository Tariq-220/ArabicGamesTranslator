// SPDX-License-Identifier: AGPL-3.0-only
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameTranslator.Core;

namespace GameTranslator.Translation;

/// <summary>Voluntary, bounded end-of-session contributions. Local memory and
/// reviewed GitHub packs are deliberately independent of this pending queue.</summary>
public sealed partial class SharedDialogueMemory
{
    public const string Origin = "https://dex-community-translation-memory.pearlypause512.chatgpt.site";
    // Site v1 exposes engine_or_cache entries publicly and does not establish
    // reviewed provenance. Delivery requires the separate versioned contract.
    // Never automatically import the old shared-dialogue.jsonl file.
    public const int MaxPending = 256;
    private const int MaxBatch = 16;
    private const long MaxFileBytes = 1_500_000;
    private readonly object gate = new();
    private readonly Func<string?> token;
    private readonly string path;
    private readonly Func<IReadOnlyList<Pair>,string,CancellationToken,Task<bool>>? submit;
    private readonly Func<bool>? backendReady;
    private readonly List<Pair> pending = [];
    private readonly HashSet<Pair> current = [];
    private CancellationTokenSource permission = new();
    private bool enabled,active,flushing,queueFull,storageFailed;
    public sealed record Pair(string Game,string Source,string Arabic);

    public SharedDialogueMemory(string directory,Func<string?> token,bool optedIn=false,
        Func<IReadOnlyList<Pair>,string,CancellationToken,Task<bool>>? verifiedPendingSubmit=null,Func<bool>? backendReady=null)
    {
        this.token=token;submit=verifiedPendingSubmit;this.backendReady=backendReady;
        path=Path.Combine(directory,"shared-contributions-v2.pending.json");
        enabled=optedIn;
        if(enabled)Load();
    }
    public bool Enabled {get{lock(gate)return enabled;}}
    public int PendingCount {get{lock(gate)return pending.Count;}}
    public bool CanSubmit => submit is not null&&(backendReady?.Invoke()??true);
    public string Status {get{lock(gate)return !enabled?(storageFailed?"المساهمة متوقفة؛ تعذّر حذف المقتطفات المعلقة. أعد المحاولة.":"المساهمة متوقفة"):
        storageFailed?"تعذر حفظ قائمة المساهمة؛ المحاولة التالية تحفظها":
        queueFull?$"القائمة ممتلئة ({pending.Count} مقطعًا)؛ لا نجمع المزيد حتى تفرغ.":
        !CanSubmit?$"بانتظار خادم مراجعة موثوق؛ {pending.Count} مقطعًا محفوظًا على جهازك":
        $"{pending.Count} مقطعًا محفوظًا على جهازك بانتظار قبول الخادم";}}

    public void SetConsent(bool accepted)
    {
        CancellationTokenSource? revoke=null;
        lock(gate)
        {
            if(accepted)
            {
                if(enabled)return;
                enabled=true;permission=new CancellationTokenSource();
                // Never restore an old revoked queue merely because consent is re-enabled.
                pending.Clear();current.Clear();Save();
                active=false;return;
            }
            enabled=false;revoke=permission;active=false;current.Clear();pending.Clear();queueFull=false;
            try{File.Delete(path);File.Delete(path+".tmp");storageFailed=false;}catch(IOException){storageFailed=true;}catch(UnauthorizedAccessException){storageFailed=true;}
        }
        revoke.Cancel();
    }
    public void BeginSession(){lock(gate){active=enabled;current.Clear();}}
    public void AbortSession(){lock(gate){active=false;current.Clear();}}
    private static string Normalize(string text)=>Regex.Replace(text.Normalize(NormalizationForm.FormC).Trim(),@"\s+"," ");

    [GeneratedRegex(@"https?://|www\.|[\w.+-]+@[\w.-]+\.[a-z]{2,}|\b(?:bearer|api[_ -]?key|password|token|passcode|otp|email|ip address)\b|(?:\d[ .+()-]?){7}|\b(?:AIza|sk-|ghp_|github_pat_|xox[baprs]-)[A-Za-z0-9_-]+|\b[0-9a-f]{16,}\b|\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}(?::fx)?\b|\b[A-Za-z0-9_-]{24,}\b|\b(?:account id|gamertag|psn id|رمز|مفتاح|حساب|كلمة مرور)\b|[<>@\\]|[\p{Cc}\p{Cf}]",RegexOptions.IgnoreCase)]
    private static partial Regex Sensitive();

    public static Pair? Candidate(string game,string source,string arabic)
    {
        string? gameId=CommunityCorrections.GameKey(game) switch{"grand theft auto vi"=>"gta6","rdr2"=>"rdr2",_=>null};
        if(gameId is null||source.Length>500||arabic.Length>800)return null;
        // Ordinary whitespace is normalized; other controls, URLs, IDs and
        // credential-like strings are rejected, not redacted or guessed.
        try{source=Normalize(source);arabic=Normalize(arabic);}catch(ArgumentException){return null;}
        if(source.Length is <2 or >240||arabic.Length is <2 or >400||source.Split(' ').Length>40||
            Sensitive().IsMatch(source)||Sensitive().IsMatch(arabic)||
            !ArabicOutputQuality.Accepts(source,arabic)||ArabicRegister.NeedsRephrase(source,arabic))return null;
        return new(gameId,source,arabic);
    }
    public void Offer(string game,string source,string arabic)
    {
        lock(gate)
        {
            if(!enabled||!active)return;
            var pair=Candidate(game,source,arabic);
            if(pair is null||current.Contains(pair)||pending.Contains(pair))return;
            if(pending.Count+current.Count>=MaxPending){queueFull=true;return;}
            current.Add(pair);
        }
    }

    // Save a finished session before any network work. Failed/unauthorized
    // batches are retained, never dequeued prior to an acknowledged success.
    public async Task EndSessionAsync()
    {
        lock(gate)
        {
            if(!enabled||!active)return;
            active=false;
            foreach(var pair in current)if(!pending.Contains(pair))pending.Add(pair);
            current.Clear();Save();
        }
        await RetryAsync().ConfigureAwait(false);
    }
    public async Task RetryAsync()
    {
        CancellationToken cancel;
        lock(gate)
        {
            if(!enabled||submit is null||flushing||active)return;
            if(storageFailed){Save();if(storageFailed)return;}
            cancel=permission.Token;flushing=true;
        }
        try
        {
            while(true)
            {
                Pair[] batch;string? credential;
                lock(gate)
                {
                    if(!enabled||cancel.IsCancellationRequested||active||pending.Count==0)return;
                    try{credential=token();}
                    catch(Exception e)when(e is IOException or UnauthorizedAccessException){return;}
                    if(credential is null||!Regex.IsMatch(credential,"^[a-f0-9]{64}$"))return;
                    batch=pending.Take(MaxBatch).ToArray();
                }
                bool accepted;
                try{cancel.ThrowIfCancellationRequested();accepted=await submit(batch,credential,cancel).ConfigureAwait(false);}
                catch(Exception e)when(e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException){return;}
                if(!accepted)return;
                lock(gate)
                {
                    if(!enabled||cancel.IsCancellationRequested)return;
                    foreach(var pair in batch)pending.Remove(pair);
                    if(pending.Count<MaxPending)queueFull=false;
                    Save();if(storageFailed)return;
                }
            }
        }
        finally{lock(gate)flushing=false;}
    }
    private void Load()
    {
        try
        {
            if(!File.Exists(path))return;
            if(new FileInfo(path).Length>MaxFileBytes){storageFailed=true;return;}
            var saved=JsonSerializer.Deserialize<List<Pair>>(File.ReadAllText(path))??[];
            foreach(var row in saved.Take(MaxPending))
            {
                if(row?.Game is null||row.Source is null||row.Arabic is null)continue;
                if(Candidate(row.Game,row.Source,row.Arabic) is {} validated&&!pending.Contains(validated))pending.Add(validated);
            }
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){storageFailed=true;}
    }
    private void Save()
    {
        try
        {
            if(!enabled)return;
            if(pending.Count==0){File.Delete(path);File.Delete(path+".tmp");storageFailed=false;return;}
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp=path+".tmp";
            File.WriteAllText(temp,JsonSerializer.Serialize(pending));
            File.Move(temp,path,true);storageFailed=false;
        }
        catch(IOException){storageFailed=true;}
        catch(UnauthorizedAccessException){storageFailed=true;}
    }
}
