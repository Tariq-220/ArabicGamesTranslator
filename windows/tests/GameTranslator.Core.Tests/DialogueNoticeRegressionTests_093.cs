// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class DialogueNoticeRegressionTests_093
{
    [Fact]public void SecondSpeakerDamageAndPunctuationAreRepairedWithoutChangingTheWords()
    {
        var c=new SpeakerReadingContinuity();
        c.Filter("Jason: We should go now.\nRaul: We have put in the work, now we get paid!",0);
        Assert.Equal("Jason: We should go now!\nRaul: We have put in the work. now we get paid.",c.Filter("Jason: We should go now!\nIkaul: We have put in the work. now we get paid.",400));
        Assert.Equal("Jason: We should go now.\nSteve: We have put in the work, now we get paid!",c.Filter("Jason: We should go now.\nSteve: We have put in the work, now we get paid!",500));
    }
    [Theory][InlineData("We have not put in the work.")][InlineData("We have 4 cars ready.")][InlineData("We have put in the work?")]
    public void ChangedWordingNumbersAndQuestionsNeverInheritAnotherTurn(string next)
    {
        var c=new SpeakerReadingContinuity();c.Filter("Jason: Stay right here.\nRaul: We have put in the work.",0);
        var source="Jason: Stay right here.\nIkaul: "+next;Assert.Equal(source,c.Filter(source,300));
    }
    [Fact]public async Task TwoTurnRereadsReusePendingTranslationWithoutAnExtraWaitOrDuplicate()
    {
        long at=0;const string first="Jason: We should leave now!\nRaul: We have put in the work, now we get paid!";
        var engine=new SlowEngine();var sender=new FakeSender();
        var pipeline=new SubtitlePipeline(new FakeReader(first,"Jason: We should leave now.\nIkaul: We have put in the work. now we get paid.",first),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,DialogueBlockOnly=true};
        await pipeline.ProcessAsync(Frame.Blank(64,64),new());await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        at=400;await pipeline.ProcessAsync(Frame.Blank(64,64),new());at=700;await pipeline.ProcessAsync(Frame.Blank(64,64),new());
        engine.Done.SetResult("جيسون: ينبغي أن نغادر الآن!\nراؤول: لقد بذلنا الجهد، وحان وقت الأجر!");await pipeline.WaitForTranslationsAsync();
        Assert.Equal(1,engine.Calls);Assert.Single(sender.Sent);Assert.Equal(0,pipeline.LastMetrics!.PipelineWaitMs);
    }
    [Fact]public async Task TallWrappedNotificationCannotBecomePhoneBubblesEvenWhenPhoneReadsFirst()
    {
        long at=0;var frame=Frame.Blank(1280,720);var source=new CropRegion(.55,.99,.62,.99);
        for(int y=(int)(720*source.Top);y<720*source.Bottom;y++)for(int x=(int)(1280*source.Left);x<1280*source.Right;x++){int n=y*frame.Stride+x*4;frame.Pixels[n]=frame.Pixels[n+1]=frame.Pixels[n+2]=235;frame.Pixels[n+3]=255;}
        var read=new Reading([new("Lucia",new(.2,.03,.7,.12)),new("Haven't got all the details yet, but",new(.1,.3,.9,.43)),new("they want me in. Need to wait for",new(.1,.52,.9,.65)),new("Nate's call before we can go.",new(.1,.78,.9,.94))]);
        var phone=ReadingArea.Phone() with{AutoDetect=false,Source=source,IntervalMs=16};var notice=ReadingArea.Notification() with{Source=source,IntervalMs=16};
        var traces=new ConcurrentQueue<AreaTrace>();var captions=new ConcurrentQueue<AreaCaption>();
        using var session=new ReadingAreaSession([phone,notice],()=>new LinesReader(read),new Engine(),()=>at);session.Trace+=traces.Enqueue;session.Caption+=captions.Enqueue;session.SetTiming(new(SettleMs:0));
        await session.ProcessAsync(frame);Assert.Contains(traces,t=>t.AreaId==phone.Id&&t.Stage=="ignored_phone_notification");
        Assert.DoesNotContain(captions,c=>c.Id==phone.Id&&!c.Clear);
    }
    [Theory][InlineData("Jason: Yeah, this really is our lucky day!","Jason: Yeäh. this reaIly is our lucky day.",true)]
    [InlineData("Jason: We need 3 cars.","Jason: We need 4 cars.",false)]
    [InlineData("Jason: We should leave.","Jason: We should not leave.",false)]
    [InlineData("Jason: We leave later.","Jason: We leave water.",false)]
    public void OnlyRecognizableGlyphVariantsShareIdentity(string first,string next,bool same)=>Assert.Equal(same,DialogueIdentity.SameUtterance(first,next));
    [Fact]public async Task GlyphAndPunctuationRereadsCannotFlashOrStackAnAlreadyVisibleReply()
    {
        long at=0;const string first="Jason: Yeah, this really is our lucky day!";
        var sender=new FakeSender();var engine=new Engine();
        var pipeline=new SubtitlePipeline(new FakeReader(first,"Jason: Yeäh. this reaIly is our lucky day.",first),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,DialogueBlockOnly=true};
        await pipeline.ProcessAsync(Frame.Blank(64,64),new());await pipeline.WaitForTranslationsAsync();
        at=200;await pipeline.ProcessAsync(Frame.Blank(64,64),new());await pipeline.WaitForTranslationsAsync();
        at=400;await pipeline.ProcessAsync(Frame.Blank(64,64),new());await pipeline.WaitForTranslationsAsync();
        Assert.Single(sender.Sent);Assert.DoesNotContain('\n',pipeline.DisplayText);Assert.Equal(0,sender.Clears);
    }
    [Fact]public async Task ARealHandsetOutsideTheIncomingCardStillTranslates()
    {
        long at=0;var frame=Frame.Blank(1280,720);Array.Fill(frame.Pixels,(byte)235);
        var phone=ReadingArea.Phone() with{AutoDetect=false,Source=new(.1,.9,.15,.4),IntervalMs=16};
        var notice=ReadingArea.Notification() with{Source=new(.65,.99,.65,.99),IntervalMs=16};
        var read=new Reading([new("Lucia",new(.3,.03,.7,.1)),new("Come and meet me at home.",new(.1,.3,.8,.4)),new("Almost there!",new(.3,.6,.9,.7))]);
        var captions=new ConcurrentQueue<AreaCaption>();using var session=new ReadingAreaSession([phone,notice],()=>new LinesReader(read),new Engine(),()=>at);session.Caption+=captions.Enqueue;session.SetTiming(new(SettleMs:0));
        await session.ProcessAsync(frame);for(int i=0;i<100&&!captions.Any(c=>c.Id==phone.Id&&!c.Clear);i++)await Task.Delay(10);
        Assert.Contains(captions,c=>c.Id==phone.Id&&!c.Clear&&c.Panel?.Kind=="phone");
    }
    [Fact]public void WhiteNotificationSurfaceCannotKeepWhiteOcrForegroundFromSurroundingScenery(){
        var frame=Frame.Blank(300,160);Array.Fill(frame.Pixels,(byte)235);
        var reading=new Reading([new("Lucia",new(.2,.1,.6,.2)),new("We are ready to leave now.",new(.1,.4,.9,.6))]);
        var source=new PanelLayout(300,160,"notification",null,[new("We are ready to leave now.","جاهزون للمغادرة الآن.",new(.1,.4,.9,.6),"#EEEEEE","#FFFFFF",.06)]);
        Assert.Equal("#182030",SourceCardLayout.Notification(frame,reading,source).Cells[0].Foreground);
    }
    sealed class Engine:ITextTranslator{public Task<string> TranslateAsync(string s,CancellationToken t=default)=>Task.FromResult("لم أحصل على كل التفاصيل، ننتظر الاتصال.");}
    sealed class SlowEngine:ITextTranslator{public int Calls;public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);public TaskCompletionSource<string> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);public Task<string> TranslateAsync(string s,CancellationToken t=default){Calls++;Started.TrySetResult();return Done.Task;}}
}
