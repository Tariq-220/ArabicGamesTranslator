// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
using GameTranslator.Core;

namespace GameTranslator.Core.Tests;

public class DialogueBacklogLatencyTests
{
    private const string First="We have to get out of here.";
    private const string Saved="Turn the engine off.";
    private const string Next="Someone is coming through the gate.";
    private static readonly Frame Image=Frame.Blank(128,72);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NextUnseenLineDoesNotWaitBehindObsoleteProviderWork(bool savedOvertook)
    {
        var clock=new TestClock();
        var provider=new SlowFirstEngine();
        using var queue=new TranslationWorkQueue(provider,clock.Read);
        var sender=new FakeSender();
        var reader=new MutableReader(First);
        var pipeline=new SubtitlePipeline(reader,queue.Dialogue,sender,clock:clock.Read)
        {SavedLookup=t=>t==Saved?"أطفئ المحرك.":null};

        await pipeline.ProcessAsync(Image,new());
        await provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        if(savedOvertook){
            clock.Now=100;reader.Text=Saved;
            await pipeline.ProcessAsync(Image,new());
            Assert.Equal("أطفئ المحرك.",Assert.Single(sender.Sent));
        }else{
            // Two blank captures establish that the old caption has left.
            clock.Now=100;reader.Text="";
            await pipeline.ProcessAsync(Image,new());
            clock.Now=100+pipeline.MissingTextMs;
            await pipeline.ProcessAsync(Image,new());
        }

        Assert.False(provider.Cancelled.Task.IsCompleted);
        clock.Now+=savedOvertook?100:SubtitlePipeline.LateResultMs+10;
        reader.Text=Next;
        await pipeline.ProcessAsync(Image,new());
        await provider.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await pipeline.WaitForTranslationsAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[]{First,Next},provider.Requests);
        Assert.Equal("هناك من يقترب من البوابة.",sender.Sent[^1]);
        Assert.DoesNotContain("علينا الخروج من هنا.",sender.Sent);
    }

    [Fact]
    public async Task APreviousReplyThatCanStillRenderIsNotCancelled()
    {
        var clock=new TestClock();
        var provider=new SlowFirstEngine();
        using var queue=new TranslationWorkQueue(provider,clock.Read);
        var sender=new FakeSender();
        var reader=new MutableReader(First);
        var pipeline=new SubtitlePipeline(reader,queue.Dialogue,sender,clock:clock.Read);
        await pipeline.ProcessAsync(Image,new());
        await provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        clock.Now=100;reader.Text=Next;
        await pipeline.ProcessAsync(Image,new());
        Assert.False(provider.Cancelled.Task.IsCompleted);

        provider.Release.TrySetResult();
        await pipeline.WaitForTranslationsAsync().WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(provider.Cancelled.Task.IsCompleted);
        Assert.Equal(new[]{"علينا الخروج من هنا.","هناك من يقترب من البوابة."},sender.Sent);
    }

    private sealed class MutableReader(string text):ITextReader
    {
        public string Text=text;
        public string Read(Frame image)=>Text;
    }

    private sealed class SlowFirstEngine:ITextTranslator
    {
        public readonly ConcurrentQueue<string> Requests=new();
        public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Cancelled=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release=new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<string> TranslateAsync(string text,CancellationToken token=default)
        {
            Requests.Enqueue(text);
            if(text!=First)return "هناك من يقترب من البوابة.";
            Started.TrySetResult();
            try{await Release.Task.WaitAsync(token);}
            catch(OperationCanceledException){Cancelled.TrySetResult();throw;}
            return "علينا الخروج من هنا.";
        }
    }
}
