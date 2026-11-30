using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class MessageRegressionTests_071
{
    [Theory]
    [InlineData("Andrés", "Andres")]
    [InlineData("Unknown Actor", "Unknown Actor")]
    [InlineData("Lucia", "لوسيا")]
    public async Task MissingThenAccentedSpeakerDoesNotRequestOrStackTheSameDialogue(string name,string variation)
    {
        long at=0;const string body="Yeah, baby! The OG's in the house! What's up, Rolo?";
        var reader=new FakeReader(body,name+": "+body,variation+": Yeah baby. The OG's in the house. What's up, Rolo?");
        var engine=new Labels();var sender=new FakeSender();
        var p=new SubtitlePipeline(reader,engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,MinimumDisplayMs=1200};
        foreach(var time in new[]{0,450,700}){at=time;await p.ProcessAsync(Frame.Blank(64,64),new());await p.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.Single(sender.Sent);Assert.DoesNotContain('\n',p.DisplayText);
    }

    [Theory]
    [InlineData("Andrés: Come over here!", "Andres: Come over here.",true)]
    [InlineData("Lucia: We have 3 cars.", "لوسيا: We have 3 cars!",true)]
    [InlineData("Jason: Come over here!", "Lucia: Come over here!",false)]
    [InlineData("Andrés: We have 3 cars.", "Andres: We have 4 cars.",false)]
    [InlineData("Andrés: We should leave.", "Andres: We should not leave.",false)]
    [InlineData("Andrés: We should leave?", "Andres: We should leave.",false)]
    [InlineData("Jason: No.\nLucia: Come over here!", "Lucia: Come over here!",false)]
    public void ExactTurnIdentityPreservesMeaningAndOtherSpeakers(string first,string second,bool same)
        =>Assert.Equal(same,DialogueIdentity.SameUtterance(first,second));

    [Fact]
    public async Task ANewKnownSpeakerSayingTheSameSentenceStillGetsItsOwnTranslation()
    {
        long at=0;var engine=new Labels();var sender=new FakeSender();
        var p=new SubtitlePipeline(new FakeReader("Jason: Come over here!","Lucia: Come over here!"),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,MinimumDisplayMs=1200};
        await p.ProcessAsync(Frame.Blank(64,64),new());await p.WaitForTranslationsAsync();at=400;
        await p.ProcessAsync(Frame.Blank(64,64),new());await p.WaitForTranslationsAsync();
        Assert.Equal(2,engine.Calls);
    }

    [Theory][InlineData(300)][InlineData(3000)]
    public async Task ALabelArrivingDuringInferenceReusesTheActiveRequest(long labelAt)
    {
        long at=0;var engine=new Pending();var sender=new FakeSender();
        var p=new SubtitlePipeline(new FakeReader("The party can finally start!","Petra: The party can finally start!"),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true};
        await p.ProcessAsync(Frame.Blank(64,64),new());await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));at=labelAt;
        await p.ProcessAsync(Frame.Blank(64,64),new());engine.Result.TrySetResult("يمكن أن تبدأ الحفلة أخيرًا!");await p.WaitForTranslationsAsync();
        Assert.Equal(1,engine.Calls);Assert.Single(sender.Sent);
    }

    sealed class Pending:ITextTranslator
    {
        public int Calls;
        public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<string> Result=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<string> TranslateAsync(string source,CancellationToken token=default){Calls++;Started.TrySetResult();return Result.Task.WaitAsync(token);}
    }

    [Fact]
    public async Task ContinuouslyVisibleLabelChangesReuseOneTranslationAfterTheFirstSecond()
    {
        long at=0;const string body="The party can finally start!";var engine=new Labels();var sender=new FakeSender();
        var p=new SubtitlePipeline(new FakeReader(body,"Petra: "+body,"Petra: "+body,body,"Petra: "+body,body,"Petra: "+body),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,ExpireWhenSourceGone=true};
        int shown=0;p.PairShown+=(_,_)=>shown++;
        foreach(var time in new[]{0,400,900,1400,1900,2500,3100}){at=time;await p.ProcessAsync(Frame.Blank(64,64),new());await p.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.Equal(1,shown);Assert.DoesNotContain('\n',p.DisplayText);
    }

    sealed class Labels:ITextTranslator
    {
        public int Calls;
        public Task<string> TranslateAsync(string source,CancellationToken token=default){Calls++;return Task.FromResult(source.Contains(':')?"أندريس: نعم يا عزيزي! كيف الحال؟":"نعم يا عزيزي! كيف الحال؟");}
    }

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
