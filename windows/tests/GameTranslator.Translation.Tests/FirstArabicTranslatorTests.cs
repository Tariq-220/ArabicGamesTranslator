// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;

namespace GameTranslator.Translation.Tests;

public sealed class FirstArabicTranslatorTests
{
    private const string Source = "Open the door.";
    private const string Arabic = "افتح الباب.";

    [Fact]
    public async Task FirstValidResultCancelsTheOtherRequestAndIsCached()
    {
        var microsoft = new PendingEngine();
        var google = new PendingEngine();
        var engine = new FirstArabicTranslator(microsoft, google);

        var translation = engine.TranslateAsync(Source);
        Assert.Equal(1, microsoft.Calls);
        Assert.Equal(1, google.Calls);
        google.Reply.SetResult(Arabic);

        Assert.Equal(Arabic, await translation.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.True(microsoft.Token.IsCancellationRequested);
        Assert.Equal(Arabic, await engine.TranslateAsync(Source));
        Assert.Equal(1, microsoft.Calls);
        Assert.Equal(1, google.Calls);
    }

    [Fact]
    public async Task DeepLWinsWhenItReturnsTheFirstValidResult()
    {
        var deepL = new PendingEngine();
        var google = new PendingEngine();
        var translation = new FirstArabicTranslator(deepL, google, "DeepL").TranslateWithProviderAsync(Source);
        Assert.Equal(1, google.Calls);
        deepL.Reply.SetResult(Arabic);
        Assert.Equal((Arabic, "DeepL"), await translation.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.True(google.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task AReadyDeepLCacheResultSkipsTheGoogleRequest()
    {
        var deepL = new PendingEngine();
        deepL.Reply.SetResult(Arabic);
        var google = new PendingEngine();

        var translation = await new FirstArabicTranslator(deepL, google, "DeepL").TranslateWithProviderAsync(Source);

        Assert.Equal((Arabic, "DeepL"), translation);
        Assert.Equal(0, google.Calls);
        Assert.Equal("", EngineComparison.Engine("الأسرع تجريبيًا — DeepL + Google"));
    }

    [Fact]
    public async Task GeminiCanWinADeepLRaceWithoutGoogle()
    {
        var deepL = new PendingEngine();
        var gemini = new PendingEngine();
        var race = new FirstArabicTranslator(deepL, gemini, "DeepL", "Gemini Flash");
        var translation = race.TranslateWithProviderAsync(Source);
        gemini.Reply.SetResult(Arabic);

        Assert.Equal((Arabic, "Gemini Flash"), await translation.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.True(deepL.Token.IsCancellationRequested);
        Assert.Equal("", EngineComparison.Engine("الأسرع تجريبيًا — DeepL + Gemini Flash"));
    }

    [Fact]
    public async Task AnEnglishReplyDoesNotWin()
    {
        var microsoft = new PendingEngine();
        var google = new PendingEngine();
        microsoft.Reply.SetResult(Source);
        var translation = new FirstArabicTranslator(microsoft, google).TranslateWithProviderAsync(Source);
        Assert.False(translation.IsCompleted);
        google.Reply.SetResult(Arabic);
        Assert.Equal((Arabic, "Google"), await translation.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task BothFailuresAndCallerCancellationAreReported()
    {
        var microsoft = new PendingEngine();
        var google = new PendingEngine();
        var engine = new FirstArabicTranslator(microsoft, google);
        microsoft.Reply.SetException(new TranslatorException(TranslatorStatus.ServiceUnreachable));
        google.Reply.SetResult("");
        var error = await Assert.ThrowsAsync<TranslatorException>(() => engine.TranslateAsync(Source));
        Assert.Equal(TranslatorStatus.OutputRejected, error.Status);

        using var cancellation = new CancellationTokenSource();
        microsoft = new PendingEngine();
        google = new PendingEngine();
        var translation = new FirstArabicTranslator(microsoft, google).TranslateAsync(Source, cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => translation);
        Assert.True(microsoft.Token.IsCancellationRequested);
        Assert.True(google.Token.IsCancellationRequested);
    }

    private sealed class PendingEngine : ITextTranslator
    {
        public TaskCompletionSource<string> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls { get; private set; }
        public CancellationToken Token { get; private set; }
        public Task<string> TranslateAsync(string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            Token = cancellationToken;
            return Reply.Task.WaitAsync(cancellationToken);
        }
    }
}
