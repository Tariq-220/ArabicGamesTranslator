// SPDX-License-Identifier: AGPL-3.0-only

using GameTranslator.Core;

namespace GameTranslator.Core.Tests;

public sealed class DexDialogueLatencyShiftLeftTests
{
    private const string Old = "Open the door.";
    private const string Next = "Come with me.";
    private static readonly Frame Image = Frame.Blank(64, 64);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task ExpiredFirstRequestStopsBlockingTheSameAlreadyQueuedReply()
    {
        long now = 0;
        var translator = new SlowFirst();
        var sender = new FakeSender();
        var pipeline = new SubtitlePipeline(new FakeReader(Old, Next, Next, Next), translator, sender, clock: () => now)
            { MinimumStableMs = 0 };
        var discarded = new List<(string, string)>();
        pipeline.LineDiscarded += (line, reason) => discarded.Add((line, reason));
        try
        {
            await Read(pipeline);
            await translator.FirstStarted.Task.WaitAsync(Deadline);
            now = 100;
            await Read(pipeline);
            now = 100 + SubtitlePipeline.LateResultMs;
            await Read(pipeline);
            Assert.False(translator.SecondStarted.Task.IsCompleted);
            Assert.False(translator.FirstCancelled.Task.IsCompleted);

            // No third subtitle: the same visible next reply must unblock at
            // the existing late-result deadline, without shortening the grace.
            now++;
            await Read(pipeline);
            await translator.SecondStarted.Task.WaitAsync(Deadline);
            await pipeline.WaitForTranslationsAsync().WaitAsync(Deadline);
            Assert.True(translator.FirstCancelled.Task.IsCompleted);
            Assert.Equal(["TR: " + Next], sender.Sent);
            Assert.Contains((Old, "expired_in_flight"), discarded);
        }
        finally
        {
            translator.ReleaseFirst.TrySetResult();
            await pipeline.WaitForTranslationsAsync().WaitAsync(Deadline);
        }
    }

    [Fact]
    public async Task SlowButStillEligibleFirstLineCanBeShownBeforeTheQueuedReply()
    {
        long now = 0;
        var translator = new SlowFirst();
        var sender = new FakeSender();
        var pipeline = new SubtitlePipeline(new FakeReader(Old, Next, Next), translator, sender, clock: () => now)
            { MinimumStableMs = 0 };
        try
        {
            await Read(pipeline);
            await translator.FirstStarted.Task.WaitAsync(Deadline);
            now = 100;
            await Read(pipeline);
            now = 100 + SubtitlePipeline.LateResultMs - 1;
            await Read(pipeline);
            translator.ReleaseFirst.TrySetResult();
            await pipeline.WaitForTranslationsAsync().WaitAsync(Deadline);
            Assert.False(translator.FirstCancelled.Task.IsCompleted);
            Assert.Equal(["TR: " + Old, "TR: " + Next], sender.Sent);
        }
        finally
        {
            translator.ReleaseFirst.TrySetResult();
            await pipeline.WaitForTranslationsAsync().WaitAsync(Deadline);
        }
    }

    private static Task Read(SubtitlePipeline pipeline) => pipeline.ProcessAsync(Image, new CropRegion());

    private sealed class SlowFirst : ITextTranslator
    {
        public TaskCompletionSource FirstStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FirstCancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource SecondStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string> TranslateAsync(string text, CancellationToken cancellationToken = default)
        {
            if (text == Old)
            {
                FirstStarted.TrySetResult();
                try { await ReleaseFirst.Task.WaitAsync(cancellationToken); }
                catch (OperationCanceledException) { FirstCancelled.TrySetResult(); throw; }
            }
            else SecondStarted.TrySetResult();
            return "TR: " + text;
        }
    }
}
