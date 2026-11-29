using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class ReadingRegressionTests_067
{
    [Fact]public async Task RecordedLostGreetingAndLabelDoNotBecomeASecondCaption()
    {
        long at=0;var sender=new FakeSender();var engine=new Engine();var p=new SubtitlePipeline(new FakeReader("Jason: Hey, babe. what you doing? You busy?","babe. what you doing? You busy?","Jason: Hey, babe. what you doing? You busy?"),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,MinimumDisplayMs=1200};
        foreach(var ms in new[]{0,900,950}){at=ms;await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.All(sender.Sent,s=>Assert.Equal("جيسون: مرحبًا عزيزتي. ماذا تفعلين؟ هل أنت مشغولة؟",s));
    }
    [Fact]public async Task ALocatedNotificationCardMayContainASpeakerLabel()
    {
        long at=0;var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)20);
        for(int y=390;y<510;y++)for(int x=220;x<750;x++)for(int c=0;c<3;c++)frame.Pixels[y*frame.Stride+x*4+c]=235;
        var area=ReadingArea.Notification() with{Source=new(0,1,0,1),IntervalMs=16};var engine=new Engine();
        using var s=new ReadingAreaSession([area],()=>new NoticeReader(),engine,()=>at);var stages=new List<AreaTrace>();s.Trace+=stages.Add;
        await s.ProcessAsync(frame);at=150;await s.ProcessAsync(frame);await Task.Delay(50);
        Assert.DoesNotContain(stages,e=>e.Stage=="ignored_wrong_content");Assert.Equal(1,engine.Calls);
    }
    [Theory]
    [InlineData("Jason: Hey, bring 2 cars to the old garage.","bring 3 cars to the old garage.")]
    [InlineData("Jason: Do not leave the bag in the car.","leave the bag in the car.")]
    [InlineData("Jason: Hey, are you still waiting for me?","are you still waiting for me.")]
    [InlineData("Jason: Hey, are you still waiting for me?","Lucia: Are you still waiting for me?")]
    public void PartialReadProtectionPreservesNewNumbersNegationQuestionsAndNamedReplies(string first,string next)
    {
        var guard=new RereadGuard();guard.Filter(first,0);Assert.Equal(next,guard.Filter(next,400));
    }
    [Fact]public async Task ANotificationCardCannotTakeAnObservedDialogueLine()
    {
        long at=0;var engine=new Engine();using var s=new ReadingAreaSession([ReadingArea.Notification() with{Source=new(0,1,0,1),IntervalMs=16}],()=>new NoticeReader(),engine,()=>at,isDialogue:(_,_)=>true);
        await s.ProcessAsync(Card());at=150;await s.ProcessAsync(Card());Assert.Equal(0,engine.Calls);
    }
    [Fact]public async Task AnInventoryFalseDetectionDoesNotCauseASecondFullRoiOcr()
    {
        var frame=Frame.Blank(400,800);Array.Fill(frame.Pixels,(byte)235);var reader=new InventoryReader();var engine=new Engine();long at=0;
        using var s=new ReadingAreaSession([ReadingArea.Phone() with{Source=new(0,1,0,1),IntervalMs=16}],()=>reader,engine,()=>at);
        await s.ProcessAsync(frame);at=200;await s.ProcessAsync(frame);Assert.Equal(2,reader.Calls);Assert.Equal(0,engine.Calls);
    }
    static Frame Card(){var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)20);for(int y=390;y<510;y++)for(int x=220;x<750;x++)for(int c=0;c<3;c++)frame.Pixels[y*frame.Stride+x*4+c]=235;return frame;}
    sealed class InventoryReader:ITextReader{public int Calls;public string Read(Frame f)=>"";public Reading ReadSpatial(Frame f){Calls++;return new([new("ITEMS",new(.1,.2,.8,.3)),new("WEAPONS",new(.1,.4,.8,.5))]);}}
    [Fact]public async Task RecordedLocalsIsLocalsDoesNotAlternateDuplicateBodies()
    {
        long at=0;var engine=new Engine();var sender=new FakeSender();var p=new SubtitlePipeline(new FakeReader("Locals: Imma break every bone you got! You feel me nah??","Is: Imma break every bone you got! You feel me nah??","Locals: Imma break every bone you got! You feel me nah??"),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,MinimumDisplayMs=1200};
        foreach(var ms in new[]{0,600,650}){at=ms;await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.Single(sender.Sent);
        var continuity=new SpeakerReadingContinuity();Assert.Equal("Is: A new sentence.",continuity.Filter("Is: A new sentence.",0));
    }
    sealed class NoticeReader:ITextReader{public string Read(Frame f)=>"";public Reading ReadSpatial(Frame f)=>new([new("Jason: I left the car at your place.",new(.1,.2,.9,.7))]);}
    sealed class Engine:ITextTranslator{public int Calls;public Task<string> TranslateAsync(string text,CancellationToken token=default){Calls++;return Task.FromResult(text.StartsWith("Jason:")?"جيسون: مرحبًا عزيزتي. ماذا تفعلين؟ هل أنت مشغولة؟":"عزيزتي، ماذا تفعلين؟ هل أنت مشغولة؟");}}
}
