using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class LatencyRecoveryTests_065
{
    [Fact]public void ThePicturedObjectiveHasAnExactReviewedTranslationWithoutRewritingOtherSentences()
    {
        Assert.Equal("ضع العبوات الناسفة عند أحد أبراج الاتصالات.",ReviewedArabicExpressions.Find("Plant the charges at one of the cell towers"));
        Assert.Null(ReviewedArabicExpressions.Find("He told us to plant the charges at one of the cell towers later."));
    }
    [Theory][InlineData("• Mia: Baby, your mama is a genius.")][InlineData("o. Mia: Baby, your mama is a genius.")][InlineData("L Mia: Baby, your mama is a genius.")][InlineData("i, Mia: Baby, your mama is a genius.")]
    public void RecordedMiaPrefixesShareTheSameSourceKey(string source)=>Assert.Equal("Mia: Baby, your mama is a genius.",ArabicGameNames.NormalizeSpeakerLabels(source));
    [Fact]public async Task RecordedMiaVariantDoesNotStackOrRequestAnotherTranslation()
    {
        long at=0;var engine=new MiaEngine();var sender=new FakeSender();var p=new SubtitlePipeline(new FakeReader("Mia: Baby, your mama is a genius.","• Mia: Baby, your mama is a genius."),engine,sender,clock:()=>at){SourceFilter=ArabicGameNames.NormalizeSpeakerLabels,KeepRapidReplies=true,GuardDamagedRereads=true};
        await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();at=411;await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();
        Assert.Equal(1,engine.Calls);Assert.Equal("ميا: أمك عبقرية.",sender.Sent[^1]);Assert.DoesNotContain('\n',sender.Sent[^1]);
    }
    [Fact]public void GroundedDuplicateSpeakerMetadataIsRemovedButADifferentSpeakerStays()
    {
        Assert.Equal("ميا: أمك عبقرية.",ArabicGameNames.Localize("Mia: Baby, your mama is a genius.","Mia: ميا: أمك عبقرية."));
        Assert.Equal("ميا: لوسيا: تعالي.",ArabicGameNames.Localize("Mia: Lucia: Come here.","Mia: Lucia: تعالي."));
    }
    [Theory][InlineData("ITEMS\nWEAPONS\nUNARMED")][InlineData("TRUFF\nJASON\nSPEED\nACCEL\nOFF-R")][InlineData("KOZLOV\nASSAUL\nACCURI\nHANDLII\nRANGE")]
    public void RecordedInventoryDoesNotBecomeAPhoneOnAPaleSurface(string text)
    {
        var reading=Read(text);Assert.True(PhoneReadingEvidence.Incompatible(reading));Assert.False(PhoneReadingEvidence.Accepts(Light(),reading,new(0,1,0,1),true,true));
    }
    [Theory][InlineData("CASH")][InlineData("KNIFE")][InlineData("CROWBAR")][InlineData("PROTEIN BARS")]
    public void AnIsolatedAllCapsHudLabelCannotClaimAPhone(string text)=>Assert.False(PhoneReadingEvidence.Accepts(Light(),new([new(text,new(.1,.3,.9,.4))]),new(0,1,0,1),true,false));
    [Fact]public void AnActualContactWithUppercaseRepliesIsStillAccepted()
    {
        Assert.True(PhoneReadingEvidence.Accepts(Light(),Read("Jason\nCALL ME\nOK"),new(0,1,0,1),false,false));
        Assert.False(PhoneReadingEvidence.Incompatible(Read("Jason\nThe weapons are in the car.\nI will wait for you.")));
    }
    [Fact]public void MissionStripExpandsWithinTheScreenAndStaysAboveTheOriginal()
    {
        var area=ReadingArea.Instructions() with{FontSize=32,Output=new(.91,.99,.4,.6),Source=new(.93,.99,.1,.9),Appearance=new(Position:"above")};
        var layout=MissionCaptionLayout.Arrange(area,"Plant the charges at one of the cell towers","ضع العبوات الناسفة عند أحد أبراج الاتصالات",1920,1080);
        Assert.True(layout.Output.Right-layout.Output.Left>.2);Assert.True(layout.Output.Bottom<=area.Source.Top);Assert.InRange(layout.Panel.Height,32,60);Assert.Equal("objective",layout.Panel.Kind);Assert.Single(layout.Panel.Cells);
    }
    [Fact]public void MapEligibilityIconsAndBrowserFooterDoNotBecomeSeparateTranslations()
    {
        var map=AuxiliaryReadingEvidence.Select(Read("MEET MIA\nL Lucia only\nMia wants to do something about the house."),ReadingAreaKind.MapCard);
        Assert.Contains(map.Lines,l=>l.Text=="Lucia only");Assert.Equal("Lucia only",MapTextPieces.CleanRow("L Lucia only"));
        Assert.Empty(AuxiliaryReadingEvidence.Select(Read("Microsoft aSTåu_\nThird Party Notices\nPrivacy & Cookies"),ReadingAreaKind.Instructions).Lines);
    }
    [Fact]public async Task AutoCropCanRecoverAContactFromTheWholeSelectedPhoneBox()
    {
        long at=0;var reader=new WidthReader();var engine=new MiaEngine();var area=ReadingArea.Phone() with{Source=new(0,1,0,1),IntervalMs=16};
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at);var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear)shown.TrySetResult(c);};
        await session.ProcessAsync(Light());at=150;await session.ProcessAsync(Light());var caption=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Contains(caption.Panel!.Cells,c=>c.Heading&&c.Source=="Jason");Assert.Equal(3,reader.Calls);Assert.Equal(1,engine.Calls);
    }
    [Fact]public async Task AMapSurfaceRejectionReportsTheReadTextInsteadOfPretendingOcrWasEmpty()
    {
        var traces=new List<AreaTrace>();string status="";using var session=new ReadingAreaSession([ReadingArea.MapCard() with{Source=new(0,1,0,1)}],()=>new MapReader(),new MiaEngine());session.Trace+=traces.Add;session.Status+=(_,s)=>status=s;
        await session.ProcessAsync(Light());Assert.Contains(traces,t=>t.Stage=="ignored_unverified_map"&&t.Source.Contains("house"));Assert.Contains("قرأ OCR",status);
    }
    static Reading Read(string text)=>new(text.Split('\n').Select((s,i)=>new TextLine(s,new(.1,.03+i*.15,.9,.08+i*.15))));
    static Frame Light(){var f=Frame.Blank(400,800);Array.Fill(f.Pixels,(byte)235);return f;}
    sealed class MiaEngine:ITextTranslator{public int Calls;public Task<string> TranslateAsync(string text,CancellationToken token=default){Calls++;return Task.FromResult("Mia: أمك عبقرية.");}}
    sealed class WidthReader:ITextReader{public int Calls;public string Read(Frame frame)=>"";public Reading ReadSpatial(Frame frame){Calls++;return frame.Width<400?LatencyRecoveryTests_065.Read("CASH"):LatencyRecoveryTests_065.Read("Jason\nMeet me at home.");}}
    sealed class MapReader:ITextReader{public string Read(Frame frame)=>"";public Reading ReadSpatial(Frame frame)=>LatencyRecoveryTests_065.Read("Mia wants to sell the house.");}
}
