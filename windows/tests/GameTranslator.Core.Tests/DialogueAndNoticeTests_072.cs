using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class DialogueAndNoticeTests_072
{
    [Theory]
    [InlineData("Randy: The owner is some dipshit tech bro I met at NINEININE.","Randy: المالك هو أحد شباب التكنولوجيا الأغبياء الذين قابلتهم في NINEININE.")]
    [InlineData("i Randy: Some marks here. But hey, we all have marks, right?\nAnd we hide them. Easy work.","i راندي: بعض العلامات هنا. لكن مهلاً، لدينا جميعًا علامات، أليس كذلك؟ ونخفيها. عمل سهل.")]
    [InlineData("r Manuel: Sit Yago. Right out of the stands.„","r مانويل: اجلس يا ياغو. مباشرةً من الأكشاك.„")]
    [InlineData("Yago: You just be there, lookin' tough. That's all I need.]\niGuardia Brother: In Spanish: Me? Not at all.","ياغو: فقط كن هناك، وتبدو قويًا. هذا كل ما أحتاجه.]\nشقيق iGuardia: بالإسبانية: أنا؟ على الإطلاق.")]
    [InlineData("Go to Leaf Links and call Randy. He'll share more info about the Mamba GT he's after.","اذهب إلى «Leaf Links» واتصل بـ «Randy». سيشاركك المزيد من المعلومات حول سيارة «Mamba GT» التي يسعى للحصول عليها.")]
    [InlineData("Deliver the Mamba GT to Leonida Auto World","تسليم سيارة Mamba GT إلى ليونيدا Auto World")]
    [InlineData("RETURN THE GT KING","أعد سيارة GT King")]
    [InlineData("RETURN OF THE G T KING","عودة ملك G T")]
    public void RecordedArabicWithGroundedNamesDoesNotDisappear(string source,string output)
        =>Assert.True(ArabicOutputQuality.Accepts(source,output));

    [Theory]
    [InlineData("Randy: Are you ready?","راندي: هل أنت ready؟")]
    [InlineData("Go now.","Go now.")]
    [InlineData("Move now.","تحرك إلى NINEININE.")]
    [InlineData("Go to NINEININE.","Go to NINEININE.")]
    [InlineData("NINEININE","NINEININE")]
    [InlineData("He feels randy.","إنه randy.")]
    [InlineData("Go to NINEININE.","اذهب إلى NINEININE2.")]
    public void GroundedNamesNeverPermitEnglishDialogueOrInventedPlaces(string source,string output)
        =>Assert.False(ArabicOutputQuality.Accepts(source,output));

    [Theory]
    [InlineData("Jason: We gonna do this, or are you just fuckin' around+l","Jason: We gonna do this, or are you just fuckin' around")]
    [InlineData("Yago: 'cause they were fucking dicks.lll","Yago: 'cause they were fucking dicks.")]
    [InlineData("Owner's Girlfriend: Jesus Christ! Oh, God.„l","Owner's Girlfriend: Jesus Christ! Oh, God.")]
    [InlineData("Yago: We do not need 3 cars.]","Yago: We do not need 3 cars.")]
    [InlineData("Go to www.lll","Go to www.lll")]
    [InlineData("Jason: I want 3 cars, not 4?","Jason: I want 3 cars, not 4?")]
    [InlineData("Use option [L].","Use option [L].")]
    [InlineData("Call Dr. Manuel.","Call Dr. Manuel.")]
    public void OnlyRecordedOcrArtifactsAreRemoved(string source,string expected)
        =>Assert.Equal(expected,DialogueOcrArtifacts.Clean(source));

    [Fact]
    public async Task AClippedSquareNotificationIsDetectedAndKeepsItsSourceLease()
    {
        long at=0;var frame=Frame.Blank(1000,800);Array.Fill(frame.Pixels,(byte)235);
        var reader=new NoticeReader();var engine=new Engine();var captions=new List<AreaCaption>();
        var area=ReadingArea.Notification() with{Source=new(.60,.92,.72,.98),IntervalMs=16};
        Assert.Null(SpatialText.FindMessage(frame));Assert.NotNull(SpatialText.FindExtendedMessage(frame));
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at);session.Caption+=captions.Add;
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear));
        Assert.Contains(captions,c=>c.Panel?.Kind=="notification");Assert.True(engine.Calls>0);
        reader.Lines=Reading.Empty;at=600;await session.ProcessAsync(frame);at=1300;await session.ProcessAsync(frame);
        Assert.DoesNotContain(captions,c=>c.Clear);
        at=1900;await session.ProcessAsync(frame);Assert.Contains(captions,c=>c.Clear);
    }

    [Theory][InlineData("FEATURES\nSECURITY\nSTYLE")][InlineData("MAP\nBRIEF\nPROGRESS")][InlineData("MISSION\nGo to the next destination.")][InlineData("Hi\nI will come meet you.")]
    public async Task PaleSceneryOrMapTextCannotClaimNotificationOwnership(string text)
    {
        var frame=Frame.Blank(1000,800);Array.Fill(frame.Pixels,(byte)235);var reader=new NoticeReader{Lines=new(text.Split('\n').Select((s,i)=>new TextLine(s,new(.1,.1+i*.17,.8,.15+i*.17))))};var engine=new Engine();
        var trace=new List<AreaTrace>();using var session=new ReadingAreaSession([ReadingArea.Notification()],()=>reader,engine);session.Trace+=trace.Add;
        await session.ProcessAsync(frame);Assert.Equal(0,engine.Calls);Assert.Contains(trace,t=>t.Stage=="ignored_unverified_notification");
    }

    [Fact]public void AClippedCardCannotTakeAnObservedDialogue()
    {
        var frame=Frame.Blank(400,240);Array.Fill(frame.Pixels,(byte)235);
        Assert.False(NotificationReadingEvidence.Accepts(frame,new NoticeReader().Lines,(_,_)=>true));
        Assert.Null(ArabicGameNames.Speaker("Leaf Links"));Assert.Null(ArabicGameNames.Speaker("Mamba GT"));
    }

    static async Task Wait(Func<bool> ready){for(int i=0;i<100&&!ready();i++)await Task.Delay(10);Assert.True(ready());}
    sealed class NoticeReader:ITextReader
    {
        public Reading Lines=new([new("Randy",new(.15,.08,.45,.15)),new("You're looking for something like this.",new(.1,.30,.9,.45))]);
        public string Read(Frame frame)=>Lines.Text;public Reading ReadSpatial(Frame frame)=>Lines;
    }
    sealed class Engine:ITextTranslator{public int Calls;public Task<string> TranslateAsync(string source,CancellationToken token=default){Calls++;return Task.FromResult("أنت تبحث عن شيء كهذا.");}}
}
