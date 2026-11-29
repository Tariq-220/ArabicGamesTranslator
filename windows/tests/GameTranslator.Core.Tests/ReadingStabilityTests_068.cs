using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class ReadingStabilityTests_068
{
    [Fact]public void RecordedDarkPhoneWithContactAndSeparateMessagesIsStillAPhone()
    {
        var frame=Frame.Blank(404,618);Array.Fill(frame.Pixels,(byte)96);
        var read=new Reading([new("Lucia",new(.3,.25,.7,.29)),new("Hang on",new(.1,.4,.4,.44)),new("Almost there",new(.5,.53,.9,.57)),new("Whats up babe?",new(.1,.66,.6,.70)),new("Not much. How about you?",new(.1,.8,.9,.84))]);
        Assert.True(PhoneReadingEvidence.Accepts(frame,read,new(.148,.861,.569,.851),false,false));
        Assert.False(PhoneReadingEvidence.Accepts(frame,new(read.Lines.Select((l,i)=>l with{Box=new(.1,.25+i*.045,.9,.29+i*.045)})),new(.148,.861,.569,.851),false,false));
    }
    [Fact]public void RecordedPartialWhiteConversationDoesNotNeedAllItsBubblesBright()
    {
        var frame=Frame.Blank(383,618);Array.Fill(frame.Pixels,(byte)235);
        var lines=new[]{"You're lucky.","You know who I got to thank?","Who none of this would be possible without??","Me????","Rex Byers from Winners Do!","Isn't it amazing what you can do when you believe in yourself?","Yeah, truly incredible."};
        var read=new Reading(lines.Select((s,i)=>new TextLine(s,new(.1,.03+i*.13,.9,.08+i*.13))));
        Assert.True(PhoneReadingEvidence.Accepts(frame,read,new(.148,.861,.569,.851),false,false));
    }
    [Fact]public void AVerifiedDarkPageSurvivesAMissingContactReadButNotAPlainMapParagraph()
    {
        var frame=Frame.Blank(404,618);Array.Fill(frame.Pixels,(byte)112);var read=new Reading(new[]{"Hang on","Almost there","Whats up babe?","Not much. How about you?"}.Select((s,i)=>new TextLine(s,new(.1,.2+i*.18,.9,.24+i*.18))));
        Assert.True(PhoneReadingEvidence.Accepts(frame,read,new(.148,.861,.569,.851),false,true));
        Assert.False(PhoneReadingEvidence.Accepts(frame,read,new(.148,.861,.569,.851),false,false));
    }
    [Fact]public async Task DarkPhoneProducesAllMessagesAndContactThroughTheLiveSession()
    {
        long at=0;var frame=Frame.Blank(1434,867);Array.Fill(frame.Pixels,(byte)112);var area=ReadingArea.Phone() with{Source=new(.148,.861,.569,.851),IntervalMs=16};var engine=new Transport();
        using var s=new ReadingAreaSession([area],()=>new DarkReader(),engine,()=>at);var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);s.Caption+=c=>{if(c.Panel?.Cells.Count(x=>x.Text.Length>0)>=5)shown.TrySetResult(c);};
        await s.ProcessAsync(frame);at=150;await s.ProcessAsync(frame);var caption=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Contains(caption.Panel!.Cells,c=>c.Heading&&c.Text=="لوسيا");Assert.Equal(1,engine.Batches);Assert.Equal(4,engine.Items);
    }
    [Fact]public void PhoneContactIsRetainedWhileMultipleMessagesConfirmTheSamePage()
    {
        var body=new[]{"Hang on","Almost there","Whats up babe?"}.Select((s,i)=>new PanelCell(s,"",new(.1,.3+i*.2,.9,.35+i*.2),"#707070","#FFFFFF",.04,Bubble:true)).ToArray();
        var tracker=new PhonePanelTracker();tracker.Observe(new(400,800,"phone",null,[new("Lucia","",new(.2,.05,.8,.1),"#707070","#FFFFFF",.04,Heading:true),..body]),0);
        var page=tracker.Observe(new(400,800,"phone",null,body),5500);Assert.Contains(page!.Cells,c=>c.Heading&&c.Source=="Lucia");
    }
    [Theory][InlineData("PHOTO STUDI(")][InlineData("PHOTO STUD\"")][InlineData("DECAL (116")][InlineData("STYLE (")]
    public void RecordedStartMenuControlsDoNotSpendObjectiveRequests(string source)=>Assert.Empty(AuxiliaryReadingEvidence.Select(Reading.FromText(source),ReadingAreaKind.Instructions).Lines);
    sealed class DarkReader:ITextReader{public string Read(Frame frame)=>"";public Reading ReadSpatial(Frame frame)=>new([new("Lucia",new(.3,.25,.7,.29)),new("Hang on",new(.1,.4,.4,.44)),new("Almost there",new(.5,.53,.9,.57)),new("Whats up babe?",new(.1,.66,.6,.70)),new("Not much. How about you?",new(.1,.8,.9,.84))]);}
    sealed class Transport:ITextTranslator{public bool BatchesTransport=>true;public int PreferredBatchSize=>4;public int Batches,Items;public Task<string> TranslateAsync(string text,CancellationToken token=default)=>throw new InvalidOperationException("Expected one transport batch");public Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<string> texts,CancellationToken token=default){Batches++;Items+=texts.Count;return Task.FromResult<IReadOnlyList<string>>(texts.Select(_=>"ترجمة عربية واضحة.").ToArray());}}
    [Theory][InlineData("Yago: yoooo you see me back there??","Yago: yoooo هل تراني هناك في الخلف؟")][InlineData("Rex Byers from Winners Do! Isn't it amazing?","ريكس بايرز من Winners Do! أليس ذلك مدهشًا؟")]
    public void RecordedSourceGroundedTermsDoNotRejectAnOtherwiseArabicNotice(string source,string output)=>Assert.True(ArabicOutputQuality.Accepts(source,output));
    [Fact]public void TranslatingASourceGreetingDoesNotPermitUntranslatedProse()
        =>Assert.False(ArabicOutputQuality.Accepts("yoooo you see me back there??","yoooo هل you see me back there??"));
    [Fact]public void ARecordedNoticeTailIsRemovedWithoutDroppingItsArabicBodyOrRealControls()
    {
        var text="Back at the crib. Heading to bed. Love ya big guy. •V •e e'";
        Assert.Equal("Back at the crib. Heading to bed. Love ya big guy.",AuxiliaryReadingEvidence.Select(Reading.FromText(text),ReadingAreaKind.Notification).Text);
        Assert.Equal("Press A then B.",AuxiliaryReadingEvidence.CleanOcrTail("Press A then B."));
        Assert.Equal("Bring 2 cars. 3",AuxiliaryReadingEvidence.CleanOcrTail("Bring 2 cars. 3"));
        Assert.Empty(AuxiliaryReadingEvidence.Select(Reading.FromText("BUY O BICK O"),ReadingAreaKind.Notification).Lines);
    }
    [Fact]public void AnAccentedLeadingOcrFragmentCanUseAnIdenticalConfirmedYagoTurn()
    {
        var c=new SpeakerReadingContinuity();c.Filter("Yago: How are you doing, brother?",0);Assert.Equal("Yago: How are you doing, brother?",c.Filter("TVÅgo: How are you doing, brother?",300));
    }
    [Fact]public async Task ANoisyAliasCannotQueueASecondSlowRequestForTheSameUtterance()
    {
        long at=0;var engine=new SlowEngine();var sender=new FakeSender();var p=new SubtitlePipeline(new FakeReader("Raul: We've put in the work, now it's time to get paid.","Ikaul: We've put in the work. now it's time to get paid.","Ikaul: We've put in the work. now it's time to get paid."),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true};
        await p.ProcessAsync(Frame.Blank(32,32),new());await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));at=1000;await p.ProcessAsync(Frame.Blank(32,32),new());at=2000;await p.ProcessAsync(Frame.Blank(32,32),new());at=2344;engine.Done.SetResult("راؤول: بذلنا الجهد، وحان وقت الحصول على أجورنا.");await p.WaitForTranslationsAsync();
        Assert.Equal(1,engine.Calls);Assert.Single(sender.Sent);Assert.Equal(0,p.LastMetrics!.PipelineWaitMs);
    }
    [Fact]public void AreaTranslationMemorySurvivesReopeningAndStaysSeparateFromDialogue()
    {
        var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try{var file=Path.Combine(root,"cache.jsonl");var dialogue=new TranslationCache(file,targetLanguage:"ar");var area=dialogue.ForIndependentArea();area.Store("Check In","تسجيل الوصول");Assert.False(dialogue.TryGet("Check In",out _));Assert.True(new TranslationCache(file,targetLanguage:"ar").ForIndependentArea().TryGet("Check In",out var result));Assert.Equal("تسجيل الوصول",result);}
        finally{Directory.Delete(root,true);}
    }
    sealed class SlowEngine:ITextTranslator{public int Calls;public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);public TaskCompletionSource<string> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);public Task<string> TranslateAsync(string text,CancellationToken token=default){Calls++;Started.TrySetResult();return Done.Task;}}
    [Fact]public async Task APhoneMessageRecognizedAfterItsDialogueRequestCannotReturnLateInTheDialogue()
    {
        bool owned=false;var engine=new CancelEngine();var sender=new FakeSender();var p=new SubtitlePipeline(new FakeReader("Ready when you are","Ready when you are","Ready when you are"),engine,sender){OwnedTextFilter=(read,_)=>owned?Reading.Empty:read};
        await p.ProcessAsync(Frame.Blank(32,32),new());await p.ProcessAsync(Frame.Blank(32,32),new());await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));owned=true;await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();Assert.Empty(sender.Sent);Assert.True(engine.Cancelled);
    }
    sealed class CancelEngine:ITextTranslator{public TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);public bool Cancelled;public async Task<string> TranslateAsync(string text,CancellationToken token=default){Started.TrySetResult();try{await Task.Delay(Timeout.Infinite,token);}catch(OperationCanceledException){Cancelled=true;throw;}return "ترجمة عربية.";}}
    [Fact]public void RecordedTwoEditSpeakerDamageUsesOnlyIdenticalRecentBody()
    {
        var c=new SpeakerReadingContinuity();c.Filter("Raul: We've put in the work, now it's time to get paid.",0);
        Assert.Equal("Raul: We've put in the work. now it's time to get paid.",c.Filter("Ikaul: We've put in the work. now it's time to get paid.",500));
        Assert.Equal("Steve: We've put in the work. now it's time to get paid.",c.Filter("Steve: We've put in the work. now it's time to get paid.",600));
    }
}
