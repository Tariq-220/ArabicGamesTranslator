using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class MessageRegressionTests_071
{
    [Fact]
    public async Task ClosedHandsetDoesNotStartSpeculativeOcrAcrossItsThreePositions()
    {
        long at=0;var reader=new Reader();var engine=new Engine();
        var cards=Enumerable.Range(0,3).Select(i=>ReadingArea.Phone() with{Id="phone-"+i,Source=new(.1,.9,.1+i*.2,.3+i*.2),IntervalMs=16});
        using var session=new ReadingAreaSession(cards,()=>reader,engine,()=>at);
        for(int i=0;i<90;i++){at=i*50;await session.ProcessAsync(Frame.Blank(800,600));}
        Assert.Equal(0,reader.Calls);Assert.Equal(0,engine.Calls);
        var dialogue=new Reading([new("Lucia: We should leave now.",new(.1,.7,.9,.8))]);
        Assert.Equal(dialogue.Lines,session.WithoutMessageText(dialogue,new(0,0,1,1)).Lines);
    }

    [Fact]
    public async Task MissingNotificationDoesNotSendFullSceneryToOcrOrTranslation()
    {
        long at=0;var reader=new Reader();var engine=new Engine();
        using var session=new ReadingAreaSession([ReadingArea.Notification() with{IntervalMs=16}],()=>reader,engine,()=>at);
        for(int i=0;i<60;i++){at=i*50;await session.ProcessAsync(Frame.Blank(800,600));}
        Assert.Equal(0,reader.Calls);Assert.Equal(0,engine.Calls);
    }

    sealed class Reader:ITextReader
    {
        public int Calls;
        public string Read(Frame frame)=>ReadSpatial(frame).Text;
        public Reading ReadSpatial(Frame frame){Calls++;return Reading.Empty;}
    }
    sealed class Engine:ITextTranslator
    {
        public int Calls;
        public Task<string> TranslateAsync(string source,CancellationToken token=default){Calls++;return Task.FromResult("ترجمة عربية واضحة.");}
    }
}
