using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class ReadingStabilityTests_066
{
    [Theory][InlineData(.84)][InlineData(.90)][InlineData(.95)]
    public void ManualObjectiveTopIsNotClampedBackToTheReadingBox(double top)
    {
        var card=ReadingArea.Instructions() with{Source=new(.80,.90,.2,.8),Output=new(top,Math.Min(1,top+.04),.2,.8),Appearance=new(Position:"custom"),FontSize=28};
        var layout=MissionCaptionLayout.Arrange(card,"Walk to Venture Apartments","اذهب إلى شقق فنتشر",1920,1080);
        Assert.Equal(top,layout.Output.Top,6);Assert.True(layout.Output.Bottom-layout.Output.Top<.05);
    }
    [Fact]public void AutomaticAbovePlacementStillStaysAboveTheSource()
    {
        var card=ReadingArea.Instructions() with{Source=new(.91,.97,.2,.8),Appearance=new(Position:"above")};
        var layout=MissionCaptionLayout.Arrange(card,"Walk to Venture Apartments","اذهب إلى شقق فنتشر",1920,1080);
        Assert.True(layout.Output.Bottom<card.Source.Top);
    }
    [Theory][InlineData("Jason: لا تكوني مثلي.","لوسيا: لا تكوني مثلي.")][InlineData("Jason: لا تكوني مثلي.","Lucia: لا تكوني مثلي.")]
    public void AConfirmedSourceSpeakerOwnsItsTranslatedLabel(string source,string output)
        =>Assert.Equal("جيسون: لا تكوني مثلي.",ArabicGameNames.Localize(source,output));
    [Fact]public void ArabicAndLatinSourceLabelsHaveTheSameCanonicalIdentity()
    {
        Assert.Equal("Lucia: Come here.",ArabicGameNames.NormalizeSpeakerLabels("لوسيا: Come here."));
        Assert.Equal("Jason: Come here.",ArabicGameNames.NormalizeSpeakerLabels("جيسون: Come here."));
    }
    [Fact]public async Task ShortFadingTurnsAreReplacedWithoutDuplicatingTheRemainingReply()
    {
        long at=0;var sender=new FakeSender();var pipeline=new SubtitlePipeline(new FakeReader("Jason: No.\nLucia: Why?","Lucia: Why?"),new Replies(),sender,clock:()=>at){KeepRapidReplies=true,MinimumDisplayMs=900};
        await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();at=200;await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();
        Assert.Equal("لوسيا: لماذا؟",sender.Sent[^1]);
    }
    [Theory][InlineData("Liason","Jason")][InlineData("Oason","Jason")][InlineData("Nason","Jason")][InlineData("•son","Jason")][InlineData("ason","Jason")][InlineData("ucia","Lucia")][InlineData("iucia","Lucia")][InlineData("Aucia","Lucia")][InlineData("OLucia","Lucia")][InlineData("VI-ucia","Lucia")][InlineData("-Lucia","Lucia")]
    public void RecordedNameVariantsNormalizeOnlyTheLabel(string damaged,string author)
    {
        Assert.Equal(author+": You alright?",ArabicGameNames.NormalizeSpeakerLabels(damaged+": You alright?"));
        Assert.Equal("I heard "+damaged+" outside.",ArabicGameNames.NormalizeSpeakerLabels("I heard "+damaged+" outside."));
    }
    [Fact]public async Task TheRecordedJasonLiasonJasonSequenceCannotAlternateOrStack()
    {
        long at=0;var engine=new CountingReplies();var sender=new FakeSender();var pipeline=new SubtitlePipeline(new FakeReader("Jason: You alright?","Liason: You alright?","Jason: You alright?","Nason: You alright?"),engine,sender,clock:()=>at){SourceFilter=ArabicGameNames.NormalizeSpeakerLabels,KeepRapidReplies=true,GuardDamagedRereads=true,MinimumDisplayMs=900};
        for(int i=0;i<4;i++){at=i*520;await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.All(sender.Sent,text=>Assert.Equal("جيسون: هل أنت بخير؟",text));
    }
    [Fact]public void WrongProviderLabelsCannotSwapTheAuthorsOfAMultiturnBlock()
        =>Assert.Equal("جيسون: لا.\nلوسيا: لماذا؟",ArabicGameNames.Localize("Jason: No.\nLucia: Why?","Lucia: لا.\nJason: لماذا؟"));
    [Theory][InlineData("NO")][InlineData("NO soon")]
    public void TheRecordedBikeSceneryCannotBecomeAnIsolatedPhone(string text)
    {
        var frame=Frame.Blank(400,800);Array.Fill(frame.Pixels,(byte)235);
        Assert.False(PhoneReadingEvidence.Accepts(frame,new([new(text,new(.2,.2,.8,.3))]),new(.18,.96,.18,.45),true,false));
    }
    [Fact]public void AGroupChatIsNotVetoedByOneDarkSenderOrBubbleEdge()
    {
        var frame=Frame.Blank(400,800);Array.Fill(frame.Pixels,(byte)235);
        var edge=new TextBox(.1,.62,.8,.68);
        for(int y=(int)(edge.Top*frame.Height)-20;y<(int)(edge.Bottom*frame.Height)+20;y++)for(int x=0;x<frame.Width;x++)for(int c=0;c<3;c++)frame.Pixels[y*frame.Stride+x*4+c]=30;
        var read=new Reading([new("Sintrontera",new(.3,.03,.8,.08)),new("Floor plans for the bank don't show roof access fyi.",new(.1,.2,.9,.3)),new("Cell towers rigged.",new(.1,.4,.8,.48)),new("Good, now get out of there.",edge)]);
        Assert.True(PhoneReadingEvidence.Accepts(frame,read,new(.18,.96,.18,.45),true,false));
        foreach(var line in read.Lines.Skip(1)){var b=line.Box!.Value;for(int y=(int)(b.Top*frame.Height)-20;y<Math.Min(frame.Height,(int)(b.Bottom*frame.Height)+20);y++)for(int x=0;x<frame.Width;x++)for(int c=0;c<3;c++)frame.Pixels[y*frame.Stride+x*4+c]=30;}
        Assert.False(PhoneReadingEvidence.Accepts(frame,new Reading(read.Lines.Skip(1)),new(.18,.96,.18,.45),true,false));
    }
    [Fact]public void UnverifiedEnglishLabelIsNotPrintedAsACharacterAndTheArabicBodySurvives()
    {
        Assert.Equal("سأكسر كل عظمة في جسدك! هل تفهمني؟",ArabicGameNames.Dialogue("Is: Imma break every bone you got! You feel me nah??","Is: سأكسر كل عظمة في جسدك! هل تفهمني؟"));
        Assert.Equal("كارل: تعال.",ArabicGameNames.Dialogue("Carl: Come here.","كارل: تعال."));
        Assert.Equal("Carl: Come here.",ArabicGameNames.Dialogue("Carl: Come here.","Carl: Come here."));
        Assert.Equal("تعال.",ArabicGameNames.Dialogue("Jason: Come here.","تعال."));
    }
    [Fact]public async Task TheRecordedLuciaSpellingAndPunctuationSequenceCannotAlternateTranslations()
    {
        long at=0;var sender=new FakeSender();var engine=new CountingReplies();var pipeline=new SubtitlePipeline(new FakeReader("ucia: I mean.„ I'll tell you when I see who we're dealing with/","Lucia: I mean.„ I'll tell you when I see who we're dealing with.","ucia: I mean.„ I'll tell you when I see who we're dealing with/","Lucia: I mean.„ I'll tell you when I see who we're dealing with."),engine,sender,clock:()=>at){SourceFilter=ArabicGameNames.NormalizeSpeakerLabels,KeepRapidReplies=true,GuardDamagedRereads=true,MinimumDisplayMs=900};
        for(int i=0;i<4;i++){at=i*520;await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.All(sender.Sent,text=>{Assert.StartsWith("لوسيا:",text);Assert.DoesNotContain('\n',text);});
    }
    sealed class CountingReplies:ITextTranslator{public int Calls;public Task<string> TranslateAsync(string text,CancellationToken token=default){Calls++;return Task.FromResult("Jason: هل أنت بخير؟");}}
    sealed class Replies:ITextTranslator {public Task<string> TranslateAsync(string text,CancellationToken token=default)=>Task.FromResult(text.Contains("Jason")?"جيسون: لا.\nلوسيا: لماذا؟":"لوسيا: لماذا؟");}
}
