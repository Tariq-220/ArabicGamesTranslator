// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;

namespace GameTranslator.Translation;

/// <summary>Opt-in race between the existing Azure Translator and Google engines.</summary>
public sealed class FirstArabicTranslator(ITextTranslator microsoft, ITextTranslator google) : ITextTranslator
{
    private readonly TranslationCache cache = new(limit: 512);
    public int PreferredBatchSize => 1;

    public async Task<string> TranslateAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(text)) return "";
        if (cache.TryGet(text, out var cached)) return cached;
        var result = await TranslateWithProviderAsync(text, cancellationToken).ConfigureAwait(false);
        cache.Store(text, result.Text);
        return result.Text;
    }

    public async Task<(string Text, string Provider)> TranslateWithProviderAsync(
        string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var race = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = new List<Task<(string? Text, string Provider, TranslatorStatus Status)>>
        {
            Attempt(microsoft, "Microsoft Azure", text, race.Token),
            Attempt(google, "Google", text, race.Token)
        };

        var failure = TranslatorStatus.ServiceUnreachable;
        try
        {
            while (pending.Count > 0)
            {
                var finished = await Task.WhenAny(pending).WaitAsync(cancellationToken).ConfigureAwait(false);
                pending.Remove(finished);
                var result = await finished.ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (result.Text is { } translated) return (translated, result.Provider);
                if (result.Status != TranslatorStatus.ServiceUnreachable) failure = result.Status;
            }
            throw new TranslatorException(failure);
        }
        finally
        {
            race.Cancel();
        }
    }

    private static async Task<(string? Text, string Provider, TranslatorStatus Status)> Attempt(
        ITextTranslator engine, string provider, string text, CancellationToken cancellationToken)
    {
        try
        {
            var translated = ArabicRegister.Normalize(await engine.TranslateAsync(text, cancellationToken).ConfigureAwait(false));
            return ArabicOutputQuality.Accepts(text, translated) && !ArabicRegister.NeedsRephrase(text, translated)
                ? (translated, provider, TranslatorStatus.Ready)
                : (null, provider, TranslatorStatus.OutputRejected);
        }
        catch (TranslatorException error)
        {
            return (null, provider, error.Status);
        }
        catch (OperationCanceledException)
        {
            return (null, provider, TranslatorStatus.ServiceUnreachable);
        }
        catch (Exception)
        {
            return (null, provider, TranslatorStatus.EngineFailed);
        }
    }
}
