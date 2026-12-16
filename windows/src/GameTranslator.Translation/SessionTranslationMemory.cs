// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;

namespace GameTranslator.Translation;

/// <summary>Local, game-scoped memory shared by providers, with separate dialogue and UI caches.</summary>
public sealed class SessionTranslationMemory(ITextTranslator primary, TranslationCache memory,
    IReadOnlyList<TranslationCache> previous, ITextTranslator? local = null) : ITextTranslator
{
    public bool SupportsStyledAreas => primary.SupportsStyledAreas;
    public bool SupportsConcurrentAreas => primary.SupportsConcurrentAreas;
    public bool BatchesTransport => primary.BatchesTransport;
    public int PreferredBatchSize => primary.PreferredBatchSize;

    public ITextTranslator ForIndependentArea() => new SessionTranslationMemory(primary.ForIndependentArea(),
        memory.ForIndependentArea(), previous.Select(cache=>cache.ForIndependentArea()).ToArray(), local);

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
        try { fresh=sources.Length==1?[await primary.TranslateAsync(sources[0],token).ConfigureAwait(false)]:
            await primary.TranslateManyAsync(sources,token).ConfigureAwait(false); }
        catch(TranslatorException error) when(local is not null&&!token.IsCancellationRequested&&
            sources.All(source=>!StyledAreaText.IsStyled(source))&&error.Status is
                TranslatorStatus.ServiceUnreachable or TranslatorStatus.ServiceBusy or TranslatorStatus.QuotaExceeded or TranslatorStatus.KeyRejected)
        {
            fresh=await local.TranslateManyAsync(sources,token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        if(fresh.Count!=sources.Length)throw new TranslatorException(TranslatorStatus.OutputRejected);
        for(int i=0;i<sources.Length;i++)
        {
            result[missing[i]]=fresh[i];
            if(!StyledAreaText.IsStyled(sources[i]))memory.Store(sources[i],fresh[i]);
        }
        return result;
    }

    private string? FindPrevious(string source)
    {
        foreach(var cache in previous)
            if(cache.TryGet(source,out var value))return value;
        return null;
    }
}
