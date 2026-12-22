// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
namespace GameTranslator.Core.Tests;

public class Windows46ShiftLeftTests
{
    private static Frame Card()
    {
        var f=Frame.Blank(800,600);
        for(int y=390;y<510;y++)for(int x=220;x<750;x++)for(int c=0;c<3;c++)f.Pixels[y*f.Stride+x*4+c]=235;
        return f;
    }
    private static TextLine Row(string text,double top=.24)=>new(text,new(.1,top,.9,top+.15));
    private sealed class Reader(Reading r):ITextReader
    {
        public Reading Current=r;
        public string Read(Frame frame)=>Current.Text;
        public Reading ReadSpatial(Frame frame)=>Current;
    }
    private sealed class Engine:ITextTranslator
    {
        public ConcurrentQueue<string> Calls=new();
        public Task<string> TranslateAsync(string text,CancellationToken token=default){Calls.Enqueue(text);return Task.FromResult("رسالة مترجمة.");}
    }
    private static async Task Wait(Func<bool> done){for(int i=0;i<100&&!done();i++)await Task.Delay(10);Assert.True(done());}
    [Theory]
    [InlineData("—2 Lucia")]
    [InlineData("Lucia")]
    [InlineData("iTUDlO O SELECT O BACK O")]
    public async Task LocatedLightCardCannotTranslateSenderOnlyOrRecordedControllerChrome(string text)
    {
        long at=100;var engine=new Engine();var shown=new ConcurrentQueue<AreaCaption>();
        var card=ReadingArea.Notification() with{Source=new(0,1,0,1),IntervalMs=16};
        using var session=new ReadingAreaSession([card],()=>new Reader(new([Row(text)])),engine,()=>at);
        session.SetTiming(new(SettleMs:0));session.Caption+=shown.Enqueue;
        await session.ProcessAsync(Card());at+=180;await session.ProcessAsync(Card());await Task.Delay(100);
        Assert.Empty(engine.Calls);Assert.DoesNotContain(shown,c=>!c.Clear);
    }
    [Fact]
    public async Task MeasuredNoticeStartsOnItsFirstReadWithoutWaitingForNextAreaCycle()
    {
        long at=100;var engine=new Engine();var shown=new ConcurrentQueue<AreaCaption>();
        var card=ReadingArea.Notification() with{Source=new(0,1,0,1),IntervalMs=450};
        var data=new Reading([Row("Lucia",.04),Row("Are you still coming to meet us?",.37)]);
        using var session=new ReadingAreaSession([card],()=>new Reader(data),engine,()=>at);
        session.SetTiming(new(SettleMs:120));session.Caption+=shown.Enqueue;
        await session.ProcessAsync(Card());
        await Wait(()=>shown.Any(c=>!c.Clear&&c.Panel!.Cells.Any(x=>!x.Heading&&x.Text.Length>0)));
        Assert.Contains("Are you still coming to meet us?",engine.Calls);
    }
    private sealed class HeaderOnlyUntilRecovery(bool recover):ITextReader
    {
        public int RecoveryReads;
        public string Read(Frame frame)=>ReadSpatial(frame).Text;
        public Reading ReadSpatial(Frame frame)
        {
            if(frame.Width>=500){
                RecoveryReads++;
                if(recover)return new([new("Lucia",new(.25,.17,.65,.22)),new("Are you still coming to meet us?",new(.17,.28,.82,.39))]);
            }
            return new([Row("Lucia",.04)]);
        }
    }
    private static Frame SmallNotice()
    {
        var f=Frame.Blank(800,600);
        for(int y=385;y<465;y++)for(int x=510;x<735;x++)for(int c=0;c<3;c++)f.Pixels[y*f.Stride+x*4+c]=235;
        return f;
    }
    [Fact]
    public async Task HeaderOnlyOcrRecoversVisibleBodyWithinSelectedNotice()
    {
        long at=100;var engine=new Engine();var reader=new HeaderOnlyUntilRecovery(true);
        var card=ReadingArea.Notification() with{Source=new(.60,.96,.58,.98),IntervalMs=450};
        using var session=new ReadingAreaSession([card],()=>reader,engine,()=>at);
        session.SetTiming(new(SettleMs:0));
        await session.ProcessAsync(SmallNotice());
        await Wait(()=>engine.Calls.Any(x=>x.Contains("Are you still coming to meet us?")));
        Assert.Equal(1,reader.RecoveryReads);
    }
    [Fact]
    public async Task RepeatedHeaderOnlyFramesDoNotCauseUnboundedRecovery()
    {
        long at=100;var engine=new Engine();var reader=new HeaderOnlyUntilRecovery(false);
        var card=ReadingArea.Notification() with{Source=new(.60,.96,.58,.98),IntervalMs=16};
        using var session=new ReadingAreaSession([card],()=>reader,engine,()=>at);
        session.SetTiming(new(SettleMs:0));
        for(int i=0;i<5;i++){await session.ProcessAsync(SmallNotice());at+=50;}
        Assert.Equal(1,reader.RecoveryReads);
        Assert.Empty(engine.Calls);
    }
    [Fact]
    public void NewIncomingCardDoesNotKeepReturningThePreviousMessage()
    {
        var tracker=new PhonePanelTracker();
        PanelLayout Notice(string body)=>new(310,120,"notification",null,[
            new("Lucia","",new(.1,.04,.8,.17),"#D6EEF1","#20232A",.08,Heading:true),
            new(body,"",new(.1,.32,.9,.74),"#D6EEF1","#20232A",.12)]);
        tracker.Observe(Notice("Meet me at the station."),100);
        var next=tracker.Observe(Notice("I am heading home now."),300);
        Assert.NotNull(next);
        Assert.Contains(next.Cells,c=>c.Source=="I am heading home now.");
        Assert.DoesNotContain(next.Cells,c=>c.Source=="Meet me at the station.");
    }
    [Fact]
    public void SimilarCompleteDialogueWithChangedNumberIsNotTheSameCaption()
    {
        var original="Jason: We need to bring 2 cars to the old garage.";
        var next="Jason: We need to bring 3 cars to the old garage.";
        var guard=new SubtitleStabilizer();
        Assert.Equal(StabilizerKind.Translate,guard.Feed(original).Kind);
        Assert.Equal(StabilizerKind.Translate,guard.Feed(next).Kind);
        Assert.False(TextMatch.IsRevision(next,original));
    }
    [Fact]
    public void SimilarDialogueWithNegationIsNotAnUnchangedCaption()
    {
        var original="Jason: We should bring the bag to the old garage.";
        var next="Jason: We should not bring the bag to the old garage.";
        var guard=new SubtitleStabilizer();
        Assert.Equal(StabilizerKind.Translate,guard.Feed(original).Kind);
        Assert.Equal(StabilizerKind.Translate,guard.Feed(next).Kind);
        Assert.False(TextMatch.IsRevision(next,original));
        Assert.True(TextMatch.IsRevision("have time for this, boy.","We do not have time for this, boy."));
    }
    [Fact]
    public void NoticeSurfaceUsesConsistentMeasuredBodyColorRatherThanGreyOutlier()
    {
        var notice=new PanelLayout(400,220,"notification",null,[
            new("A first fragment","النص الأول",new(.1,.12,.9,.26),"#909090","#FFFFFF",.10),
            new("More words here","النص الثاني",new(.1,.32,.9,.46),"#D6EEF1","#20232A",.10),
            new("A final row","النص الثالث",new(.1,.52,.9,.67),"#D5EDF0","#20232A",.10)]);
        var result=TipReading.PlaceNotice(notice,new(.65,.50,.98,.78),1920,1080,24,true)!.Value;
        Assert.All(result.Panel.Cells,cell=>Assert.Equal("#D6EEF1",cell.Background));
        Assert.Equal("#20232A",result.Panel.Cells[0].Foreground);
    }
    [Fact]
    public async Task VerifiedCheatsMenuUsesReadyLabelsOnFirstRead()
    {
        long at=100;var engine=new Engine();var shown=new ConcurrentQueue<AreaCaption>();
        var card=ReadingArea.Menu() with{Source=new(0,1,0,1),IntervalMs=450};
        var data=new Reading([new("CHEATS",new(.05,.02,.22,.045)),new("PLAYER",new(.1,.12,.25,.14)),
            new("COMBAT",new(.3,.12,.45,.14)),new("SPAWN VEHICLE",new(.5,.12,.74,.14))]);
        using var session=new ReadingAreaSession([card],()=>new Reader(data),engine,()=>at);
        session.SetTiming(new(SettleMs:120));session.Caption+=shown.Enqueue;
        await session.ProcessAsync(Card());
        await Wait(()=>shown.Any(c=>!c.Clear&&c.Text.Contains("رموز الغش")));
        Assert.Empty(engine.Calls);
    }
    [Fact]
    public void GroundedAcronymAndInterjectionDoNotRejectAnOtherwiseArabicDialogue()
    {
        Assert.True(ArabicOutputQuality.Accepts("I went to my plastic surgeon for a BBL.","ذهبت إلى جراح التجميل الخاص بي لإجراء عملية تكبير المؤخرة (BBL)."));
        Assert.True(ArabicOutputQuality.Accepts("Local: In Spanish: Pfft, c'mon. Stop eating shit","أحد السكان: بالإسبانية: Pfft، هيا. توقف عن أكل القذارة"));
        Assert.False(ArabicOutputQuality.Accepts("He came home.","عاد إلى المنزل BBL."));
        Assert.False(ArabicOutputQuality.Accepts("Tourists: Fuck that the cops can deal with you. K UP","السياح: تباً، فليتعامل معك رجال الشرطة. K up"));
    }
}
