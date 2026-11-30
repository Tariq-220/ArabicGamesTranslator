using System.Collections.Concurrent;
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class RecoveryTests_074
{
    [Theory]
    [InlineData("Lucia: We should leave\nright now!", "لوسيا: We should leave right now!", true)]
    [InlineData("Jason: Stay right here.\nLucia: I will come back!", "جيسون: Stay right here.\nلوسيا: I will come back!", true)]
    [InlineData("Jason: Stay right here.\nLucia: I will come back!", "Jason: Stay right here.\nLucia: I will not come back!", false)]
    [InlineData("Jason: Stay right here.\nLucia: I will come back!", "Lucia: Stay right here.\nJason: I will come back!", false)]
    [InlineData("Jason: Stay right here.\nLucia: I will come back!", "Lucia: I will come back!", false)]
    public void VisualWrappingAndLabelScriptDoNotCreateAnotherTurn(string first,string second,bool same)
        =>Assert.Equal(same,DialogueIdentity.SameUtterance(first,second));

    [Fact]public async Task ValidMapDescriptionDoesNotDependOnRecognizingTheNavigation()
    {
        long at=0;var reader=new Reader(()=>new([new("Venture Apartments",new(.1,.1,.9,.18)),new("A residential building with parking nearby.",new(.1,.3,.9,.4))]));
        var engine=new Engine();var captions=new ConcurrentQueue<AreaCaption>();var frame=Frame.Blank(1000,800);Array.Fill(frame.Pixels,(byte)40);
        using var session=new ReadingAreaSession([ReadingArea.MapCard() with{IntervalMs=16}],()=>reader,engine,()=>at,game:"GTA6");session.Caption+=captions.Enqueue;
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear));
        Assert.Contains(engine.Sources,s=>s.Contains("residential"));Assert.Equal(2,reader.Calls);
    }

    [Fact]public async Task TallClippedNotificationCanRecoverFromItsSelectedBox()
    {
        long at=0;var frame=Frame.Blank(1000,800);Array.Fill(frame.Pixels,(byte)235);
        var area=ReadingArea.Notification() with{Source=new(.60,.99,.75,.99),IntervalMs=16};
        var crop=RegionCropper.Crop(frame,area.Source);Assert.Null(SpatialText.FindMessage(crop));Assert.Null(SpatialText.FindExtendedMessage(crop));
        var reader=new Reader(()=>new([new("Randy",new(.1,.05,.5,.10)),new("I will come meet you.",new(.1,.3,.9,.4))]));
        var captions=new ConcurrentQueue<AreaCaption>();using var session=new ReadingAreaSession([area],()=>reader,new Engine(),()=>at);session.Caption+=captions.Enqueue;
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear));
        Assert.Contains(captions,c=>c.Panel?.Kind=="notification"&&!c.Clear);
    }

    [Fact]public async Task AlternatingWrappedReadingsOfOneDialogueDoNotRequestOrDisplayItTwice()
    {
        long at=0;var engine=new Engine();var sender=new FakeSender();
        var reader=new FakeReader("Lucia: We should leave\nright now!","لوسيا: We should leave right now!","Lucia: We should leave\nright now!","لوسيا: We should leave right now!");
        var pipeline=new SubtitlePipeline(reader,engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,MinimumDisplayMs=1200};
        var shown=0;pipeline.PairShown+=(_,_)=>shown++;pipeline.PairRestored+=(_,_)=>shown++;
        foreach(var time in new[]{0,400,800,1200}){at=time;await pipeline.ProcessAsync(Frame.Blank(64,64),new());await pipeline.WaitForTranslationsAsync();}
        Assert.Single(engine.Sources);Assert.Equal(1,shown);Assert.Single(sender.Sent);
    }
    static async Task Wait(Func<bool> ready){for(int i=0;i<200&&!ready();i++)await Task.Delay(10);Assert.True(ready());}
    sealed class Reader(Func<Reading> read):ITextReader{public int Calls;public string Read(Frame f)=>read().Text;public Reading ReadSpatial(Frame f){Calls++;return read();}}
    sealed class Engine:ITextTranslator{public readonly ConcurrentQueue<string> Sources=new();public Task<string> TranslateAsync(string s,CancellationToken token=default){Sources.Enqueue(s);return Task.FromResult("يجب أن نغادر الآن.");}}
}
