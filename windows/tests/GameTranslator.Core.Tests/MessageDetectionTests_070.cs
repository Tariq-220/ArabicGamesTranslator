using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class MessageDetectionTests_070
{
    [Theory][InlineData("Jason",.18)][InlineData("Lucia",.54)]
    public async Task ExpandedDimPhoneRoiStillReadsAllMessagesWithoutBrightPixelGate(string contact,double left)
    {
        long at=0;var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)40);
        var reader=new Reader(Chat(contact,left));var engine=new Engine();var captions=new List<AreaCaption>();
        var card=ReadingArea.Phone() with{Source=new(.129,.830,.364,.732),IntervalMs=16};
        using var session=new ReadingAreaSession([card],()=>reader,engine,()=>at);session.Caption+=captions.Add;
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear));
        Assert.True(reader.Calls>=2);Assert.Equal(3,engine.Calls);
        Assert.Contains(captions,c=>c.Panel?.Cells.Any(x=>x.Heading&&x.Source==contact)==true);
        Assert.All(engine.Sources,s=>Assert.DoesNotContain(':',s));
    }
    [Fact]public async Task TightNotificationThatTouchesTheSelectionEdgesGetsTextVerification()
    {
        long at=0;var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)235);
        var reader=new Reader(new([new("Andy",new(.1,.10,.3,.16)),new("I left the car outside.",new(.1,.30,.9,.37))]));var engine=new Engine();var captions=new List<AreaCaption>();
        var card=ReadingArea.Notification() with{IntervalMs=16};using var session=new ReadingAreaSession([card],()=>reader,engine,()=>at);session.Caption+=captions.Add;
        Assert.Null(SpatialText.FindMessage(frame));
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear));
        Assert.Contains(engine.Sources,s=>s.Contains("car outside"));Assert.True(captions.Last(c=>!c.Clear).Output.Bottom-captions.Last(c=>!c.Clear).Output.Top<.2);
    }
    [Theory][InlineData("FEATURES\nSECURITY\nSTYLE")][InlineData("MAP\nBRIEF\nPROGRESS")][InlineData("ITEMS\nWEAPONS\nUNARMED")]
    public void PhoneFocusDoesNotClaimMenusAndMapPanels(string source)
    {
        var rows=Chat("Jason",.2).Lines.Concat(source.Split('\n').Select((s,i)=>new TextLine(s,new(.2,.8+i*.04,.8,.83+i*.04))));
        Assert.Null(MessageRegionEvidence.Phone(Frame.Blank(400,600),new(rows),new(0,0,1,1)));
    }
    [Fact]public void AHeaderAboveOneWrappedParagraphIsNotEnoughForADarkPhone()
    {
        var rows=new Reading([new("Jason",new(.3,.1,.5,.14)),new("This is one continuous paragraph.",new(.2,.3,.8,.34)),new("It wraps onto another line.",new(.2,.35,.8,.39)),new("And this is its final line.",new(.2,.40,.8,.44))]);
        Assert.Null(MessageRegionEvidence.Phone(Frame.Blank(400,600),rows,new(0,0,1,1)));
    }
    [Fact]public void SceneryDialogueAndFullScreenCannotBecomeFallbackNotifications()
    {
        var frame=Frame.Blank(400,200);Array.Fill(frame.Pixels,(byte)235);
        var rows=new Reading([new("Andy",new(.1,.1,.4,.2)),new("I left the car outside.",new(.1,.35,.9,.45))]);
        Assert.Null(MessageRegionEvidence.Notification(frame,rows,new(0,1,0,1)));
        Assert.Null(MessageRegionEvidence.Notification(frame,rows,new(.6,.9,.6,.95),(_,_)=>true));
        Assert.Null(MessageRegionEvidence.Notification(frame,new([new("Drive towards the next intersection.",new(.1,.2,.9,.3))]),new(.6,.9,.6,.95)));
    }
    [Fact]public async Task NoMessageFallbackOcrIsThrottledInsteadOfScanningEveryFrame()
    {
        long at=0;var reader=new Reader(Reading.Empty);var engine=new Engine();var frame=Frame.Blank(800,600);
        using var session=new ReadingAreaSession([ReadingArea.Phone() with{IntervalMs=16}],()=>reader,engine,()=>at);
        for(int i=0;i<10;i++){at=i*50;await session.ProcessAsync(frame);}
        Assert.Equal(1,reader.Calls);Assert.Equal(0,engine.Calls);
    }
    [Fact]public async Task APartialDimPageKeepsItsVerifiedCropAndDoesNotClearOtherBubbles()
    {
        long at=0;var source=new CropRegion(.129,.830,.364,.732);var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)40);
        var full=Chat("Jason",.18);var fullWidth=(int)((source.Right-source.Left)*frame.Width);var fullHeight=(int)((source.Bottom-source.Top)*frame.Height);
        var focus=MessageRegionEvidence.Phone(Frame.Blank(fullWidth,fullHeight),full,new(source.Left,source.Top,source.Right,source.Bottom));Assert.NotNull(focus);
        var reader=new PartialReader(full,focus!,fullWidth);var engine=new Engine();var captions=new List<AreaCaption>();var trace=new List<AreaTrace>();
        using var session=new ReadingAreaSession([ReadingArea.Phone() with{Source=source,IntervalMs=16}],()=>reader,engine,()=>at);session.Caption+=captions.Add;session.Trace+=trace.Add;
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await Wait(()=>captions.Any(c=>!c.Clear&&c.Panel?.Cells.Count(x=>!string.IsNullOrWhiteSpace(x.Text))==4));
        var original=captions.Last(c=>!c.Clear).Panel!;reader.Partial=true;
        foreach(var time in new[]{450,750,1100,1450,1900,2300}){at=time;await session.ProcessAsync(frame);}
        Assert.DoesNotContain(captions,c=>c.Clear);Assert.DoesNotContain(trace,t=>t.Stage=="ignored_unverified_phone");Assert.Equal(3,engine.Calls);
        Assert.Equal(original.Cells.Select(c=>c.Box),captions.Last(c=>!c.Clear).Panel!.Cells.Select(c=>c.Box));
    }
    [Fact]public void TwoMatchingMessagesCanConfirmAPartialDimPageButOneCannot()
    {
        var frame=Frame.Blank(300,600);var rows=Chat("Jason",.18).Lines.Take(3).ToArray();
        Assert.True(PhoneReadingEvidence.Accepts(frame,new(rows),new(.1,.9,.5,.8),true,true));
        Assert.False(PhoneReadingEvidence.Accepts(frame,new(rows),new(.1,.9,.5,.8),true,false));
        Assert.False(PhoneReadingEvidence.Accepts(frame,new(rows.Take(2)),new(.1,.9,.5,.8),true,true));
    }
    static Reading Chat(string contact,double left)=>new([new(contact,new(left+.08,.15,left+.20,.19)),new("Hang on",new(left,.32,left+.26,.37)),new("Almost there!",new(left+.03,.53,left+.32,.58)),new("I will come meet you.",new(left,.74,left+.36,.79))]);
    static async Task Wait(Func<bool> done){for(int i=0;i<100&&!done();i++)await Task.Delay(10);Assert.True(done());}
    sealed class Reader(Reading reading):ITextReader{public int Calls;public string Read(Frame frame)=>reading.Text;public Reading ReadSpatial(Frame frame){Calls++;return reading;}}
    sealed class PartialReader(Reading full,CropRegion focus,int fullWidth):ITextReader{public bool Partial;public string Read(Frame f)=>ReadSpatial(f).Text;public Reading ReadSpatial(Frame f){var rows=Partial?new Reading(full.Lines.Take(3)):full;return f.Width==fullWidth?rows:MessageRegionEvidence.Project(rows,focus);}}
    sealed class Engine:ITextTranslator{public int Calls;public List<string> Sources=[];public Task<string> TranslateAsync(string source,CancellationToken token=default){Calls++;Sources.Add(source);return Task.FromResult("ترجمة عربية واضحة.");}}
}
