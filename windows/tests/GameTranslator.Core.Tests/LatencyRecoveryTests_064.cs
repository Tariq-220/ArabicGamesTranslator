using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class LatencyRecoveryTests_064
{
    [Fact]public void ObjectiveFontAndBoxDoNotFollowTheChangingOcrInkSize()
    {
        var area=ReadingArea.Instructions() with{FontSize=34,Output=new(.8,.835,.2,.8)};
        var first=MissionCaptionLayout.Arrange(area,"Pick up the package","التقط الطرد",1920,1080);
        var second=MissionCaptionLayout.Arrange(area,"Deliver the package to the Cellerica stall","سلّم الطرد إلى كشك سيليريكا",1920,1080);
        foreach(var layout in new[]{first,second}){var cell=Assert.Single(layout.Panel.Cells);Assert.Equal(34,cell.LineHeight*layout.Panel.Height,6);Assert.Equal(new TextBox(0,0,1,1),cell.Box);Assert.True(layout.Output.Right-layout.Output.Left>=area.Output.Right-area.Output.Left);Assert.True(layout.Panel.Height>34*1.8);}
    }
    [Fact]public void LongerObjectivesGrowSidewaysAndStayInASingleLineStrip()
    {
        var area=ReadingArea.Instructions() with{FontSize=38,Output=new(.94,.98,.4,.6),Appearance=new(Position:"above")};
        var layout=MissionCaptionLayout.Arrange(area,"Objective","سلّم الطرد إلى كشك سيليريكا ثم عُد إلى السيارة وانتظر وصول لوسيا.",1920,1080);
        Assert.InRange(layout.Panel.Height,38,75);Assert.Equal("objective",layout.Panel.Kind);Assert.Equal(38,Assert.Single(layout.Panel.Cells).LineHeight*layout.Panel.Height,6);Assert.InRange(layout.Output.Bottom,0,area.Source.Top);Assert.InRange(layout.Output.Top,0,1);Assert.True(layout.Output.Right-layout.Output.Left>area.Output.Right-area.Output.Left);
    }
    [Fact]public void OutputResizeAndManualFontAreIndependentOfSourceAndOtherCards()
    {
        var original=ReadingArea.Instructions();var other=ReadingArea.CarPhone();var bigger=original.ResizeOutput(1.2).WithFontSize(36);
        Assert.Equal(original.Source,bigger.Source);Assert.Equal(original.Id,bigger.Id);Assert.False(bigger.Appearance!.MatchSize);Assert.Equal(36,bigger.FontSize);Assert.True(bigger.Output.Right-bigger.Output.Left>original.Output.Right-original.Output.Left);Assert.Equal(ReadingArea.CarPhone().Source,other.Source);
        Assert.InRange(original.ResizeOutput(100).Output.Bottom,0,1);Assert.Equal(original,original.ResizeOutput(double.NaN));
    }
    [Fact]public async Task AnObjectiveUsesTheFullOutputBoxAndConfiguredFontAfterTranslation()
    {
        long at=0;var area=ReadingArea.Instructions() with{Source=new(0,1,0,1),FontSize=36,IntervalMs=16};var reader=new SpatialReader("Pick up the package");
        using var session=new ReadingAreaSession([area],()=>reader,new SpeakerEngine(),()=>at);var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear)shown.TrySetResult(c);};
        await session.ProcessAsync(Light());at=150;await session.ProcessAsync(Light());var caption=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(36,caption.FontSize);Assert.True(caption.Output.Right-caption.Output.Left>=area.Output.Right-area.Output.Left);Assert.Equal(36*400d/1920,Assert.Single(caption.Panel!.Cells).LineHeight*caption.Panel.Height,6);
    }
    [Theory][InlineData(ReadingAreaKind.Instructions)][InlineData(ReadingAreaKind.MapCard)]
    public async Task ANewNearlyIdenticalObjectiveOrMapSourceDoesNotInheritARejectedSourcesBackoff(ReadingAreaKind kind)
    {
        const string first="Collect the package from the Cellerica stall 1.";const string next="Collect the package from the Cellerica stall 2.";
        Assert.True(TextMatch.IsSimilar(TextMatch.Normalize(first),TextMatch.Normalize(next),.94));
        long at=0;var reader=new SpatialReader(first);var engine=new RejectFirstObjective();var area=(kind==ReadingAreaKind.Instructions?ReadingArea.Instructions():ReadingArea.MapCard()) with{Source=new(0,1,0,1),Structured=false,IntervalMs=16};
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at);var rejected=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);session.Status+=(_,s)=>{if(s.Contains("لم يُقبل"))rejected.TrySetResult();};
        var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear)shown.TrySetResult(c);};var frame=kind==ReadingAreaKind.MapCard?Frame.Blank(400,800):Light();
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);await rejected.Task.WaitAsync(TimeSpan.FromSeconds(3));await Task.Delay(20);
        reader.Source=new([new(next,new(.1,.2,.9,.3))]);at=200;await session.ProcessAsync(frame);at=350;await session.ProcessAsync(frame);await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(new[]{first,next},engine.Requested);
    }
    [Fact]public async Task NotificationSurvivesOcrBlinksRenewsWhileEnglishRemainsAndHasABoundedReadingGrace()
    {
        long at=0;var reader=new SpatialReader("Andy\nI will meet you at the store.");var original=reader.Source;var area=ReadingArea.Notification() with{Source=new(0,1,0,1),AutoDetect=false,IntervalMs=16,DurationMs=1200};
        using var session=new ReadingAreaSession([area],()=>reader,new SpeakerEngine(),()=>at);var captions=new System.Collections.Concurrent.ConcurrentQueue<AreaCaption>();var shown=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{captions.Enqueue(c);if(!c.Clear)shown.TrySetResult();};
        await session.ProcessAsync(Light());at=150;await session.ProcessAsync(Light());await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        reader.Source=Reading.Empty;at=550;await session.ProcessAsync(Light());at=1050;await session.ProcessAsync(Light());Assert.DoesNotContain(captions,c=>c.Clear);
        reader.Source=original;foreach(var time in new[]{1100,1750,2400,3050}){at=time;await session.ProcessAsync(Light());}Assert.DoesNotContain(captions,c=>c.Clear);Assert.True(captions.Count>=4);
        reader.Source=Reading.Empty;at=3300;await session.ProcessAsync(Light());at=4400;await session.ProcessAsync(Light());Assert.DoesNotContain(captions,c=>c.Clear);at=4550;await session.ProcessAsync(Light());Assert.Contains(captions,c=>c.Clear);
    }
    [Fact]public async Task DisabledBikeCardDoesNotCreateAReaderOrSpendProviderWork()
    {
        int readers=0;var bike=ReadingArea.BikePhone().Validate();Assert.False(bike.Enabled);Assert.Equal("bike",bike.Variant);Assert.False(bike.SamePreset(ReadingArea.Phone()));Assert.False(bike.SamePreset(ReadingArea.CarPhone()));
        using var session=new ReadingAreaSession([bike],()=>{readers++;return new SpatialReader("Jason\nMeet me at home.");},new SpeakerEngine());await session.ProcessAsync(Light());Assert.Equal(0,readers);
        var dialogue=new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,new(),new());var restored=ReadingLayout.Import(new ReadingLayout(1,[dialogue,ReadingArea.Phone(),ReadingArea.CarPhone(),bike]).Export()).Areas.Single(a=>a.Variant=="bike");
        Assert.Equal(bike.Source,ReadingArea.Restore(restored with{Source=new(.2,.8,.1,.9)}).Source);Assert.Equal(bike.Output,restored.Output);
    }
    [Fact]public async Task OverlappingBikeCarAndRegularPhoneCardsOnlyDisplayOneCopy()
    {
        long at=0;var phone=ReadingArea.Phone() with{AutoDetect=false,Source=new(0,1,0,.98),IntervalMs=16};var car=ReadingArea.CarPhone() with{AutoDetect=false,Source=new(0,1,.01,.99),IntervalMs=16};var bike=ReadingArea.BikePhone() with{Enabled=true,AutoDetect=false,Source=new(0,1,.02,1),IntervalMs=16};
        using var session=new ReadingAreaSession([phone,car,bike],()=>new SpatialReader("Jason\nMeet me at home."),new SpeakerEngine(),()=>at);var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);var captions=new System.Collections.Concurrent.ConcurrentQueue<AreaCaption>();session.Caption+=c=>{if(!c.Clear){captions.Enqueue(c);shown.TrySetResult(c);}};
        for(int i=0;i<3;i++)await session.ProcessAsync(Light());at=150;for(int i=0;i<3;i++)await session.ProcessAsync(Light());await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.All(captions,c=>Assert.Equal(phone.Id,c.Id));
    }
    [Fact]public async Task DifferentPartialPhoneCropsCannotStackAndTheCompleteReadingWins()
    {
        long at=0;int made=0;var partial=ReadingArea.CarPhone() with{AutoDetect=false,Source=new(0,1,0,.3),IntervalMs=16};var full=ReadingArea.Phone() with{AutoDetect=false,Source=new(0,1,.5,1),IntervalMs=16};
        var shortRead=new SpatialReader("Jason\nCouple mins!");var complete=new SpatialReader("Jason\nAlmost there\nI will come meet you.\nYoo what you doin?\nStepped out and walked through town.");
        using var session=new ReadingAreaSession([partial,full],()=>made++==0?shortRead:complete,new SpeakerEngine(),()=>at);
        var active=new System.Collections.Concurrent.ConcurrentDictionary<string,bool>();var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);int maximum=0;
        session.Caption+=c=>{if(c.Clear)active.TryRemove(c.Id,out _);else {active[c.Id]=true;maximum=Math.Max(maximum,active.Count);shown.TrySetResult(c);}};
        await session.ProcessAsync(Light());await session.ProcessAsync(Light());at=150;await session.ProcessAsync(Light());await session.ProcessAsync(Light());
        Assert.Equal(full.Id,(await shown.Task.WaitAsync(TimeSpan.FromSeconds(3))).Id);Assert.Equal(1,maximum);Assert.False(active.ContainsKey(partial.Id));
    }
    [Fact]public async Task ASlowLosingCarTranslationCannotReappearOverTheWinningPhone()
    {
        long at=0;int made=0;var partial=ReadingArea.CarPhone() with{AutoDetect=false,Source=new(0,1,0,.3),IntervalMs=16};var full=ReadingArea.Phone() with{AutoDetect=false,Source=new(0,1,.5,1),IntervalMs=16};var engine=new SlowCarEngine();
        var shortRead=new SpatialReader("Jason\nWait for me in the parking lot.");var complete=new SpatialReader("");
        using var session=new ReadingAreaSession([partial,full],()=>made++==0?shortRead:complete,engine,()=>at);var captions=new System.Collections.Concurrent.ConcurrentQueue<AreaCaption>();var shown=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear){captions.Enqueue(c);if(c.Id==full.Id)shown.TrySetResult();}};
        await session.ProcessAsync(Light());at=150;await session.ProcessAsync(Light());await session.ProcessAsync(Light());await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        complete.Source=new SpatialReader("Jason\nAlmost there\nI will come meet you.\nYoo what you doin?").Source;at=200;await session.ProcessAsync(Light());at=350;await session.ProcessAsync(Light());await session.ProcessAsync(Light());await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        engine.Release.TrySetResult("انتظرني في موقف السيارات.");await Task.Delay(30);Assert.All(captions,c=>Assert.Equal(full.Id,c.Id));
    }
    [Theory][InlineData(false)][InlineData(true)]
    public void BrightMapAroundADarkMissionTooltipCannotBecomeAPhoneEvenAfterARecognizedPage(bool knownPage)
    {
        var frame=Light();var reading=new Reading([new("DELIVER PRODUCTS",new(.1,.04,.8,.08)),new("L Lucia only",new(.1,.22,.8,.26)),new("Available during the day. Deliver the products.",new(.1,.3,.9,.4))]);
        foreach(var line in reading.Lines)Paint(frame,line.Box!.Value,24);
        Assert.True(SpatialText.PhoneSurfacePresent(frame,new(0,1,0,1)));Assert.False(SpatialText.IsConversation(reading));
        Assert.False(PhoneReadingEvidence.Accepts(frame,reading,new(.201,.837,.525,.772),true,knownPage));
    }
    [Fact]public async Task ACarPhoneCannotRequestOrOwnMapTooltipText()
    {
        long at=0;var reader=new SpatialReader("");reader.Source=new([new("DELIVER PRODUCTS",new(.1,.04,.8,.08)),new("L Lucia only",new(.1,.22,.8,.26)),new("Available during the day. Deliver the products.",new(.1,.3,.9,.4))]);
        var frame=Light();foreach(var line in reader.Source.Lines)Paint(frame,line.Box!.Value,24);
        var area=ReadingArea.Phone() with{Name="جوال السيارة",AutoDetect=false,Source=new(0,1,0,1),IntervalMs=16};var engine=new SpeakerEngine();
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at);var captions=new List<AreaCaption>();session.Caption+=captions.Add;
        await session.ProcessAsync(frame);at=150;await session.ProcessAsync(frame);
        Assert.Empty(engine.Requested);Assert.DoesNotContain(captions,c=>!c.Clear);Assert.Equal(reader.Source.Lines.Count,session.WithoutMessageText(reader.Source,new(0,0,1,1)).Lines.Count);
    }
    [Theory][InlineData("CALL ME")][InlineData("Sure")][InlineData("Fine")]
    public void AShortReplyOnAnActualBubbleRemainsPhoneContent(string reply)
    {
        var frame=Light();var reading=new Reading([new("Unlisted Friend",new(.3,.04,.7,.08)),new(reply,new(.1,.25,.6,.3))]);
        Assert.True(PhoneReadingEvidence.Accepts(frame,reading,new(0,1,0,1),false,false));
        var panel=SpatialText.Build(frame,reading,ReadingAreaKind.Phone,false);var tracker=new PhonePanelTracker();
        Assert.NotNull(tracker.Observe(panel,0));Assert.Contains(panel.Cells,c=>c.Source==reply&&PhonePanelTracker.Body(c));
        Paint(frame,reading.Lines[1].Box!.Value,24);Assert.False(PhoneReadingEvidence.Accepts(frame,reading,new(0,1,0,1),false,true));
    }
    [Fact]public void ARealPhoneMayDiscussAMapMissionWithoutBeingDiscarded()
    {
        var reading=new Reading([new("Unlisted Friend",new(.3,.04,.7,.08)),new("The map shows a mission. Call me when you get there.",new(.1,.22,.9,.3))]);
        Assert.True(PhoneReadingEvidence.Accepts(Light(),reading,new(0,1,0,1),true,false));
    }
    [Fact]public async Task APlainMapKeepsTranslatedProseWhenTheSeparateTitleIsRejected()
    {
        long at=0;var engine=new MapEngine();var area=ReadingArea.MapCard() with{Source=new(0,1,0,1),Structured=false,IntervalMs=16};
        var reader=new SpatialReader("UNKNOWN VENUE\nA small place that sells\nfood and drinks.\nFEATURES");
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at);
        var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);var trace=new System.Collections.Concurrent.ConcurrentBag<AreaTrace>();
        var final=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);session.Status+=(_,status)=>{if(status.Contains("بعض الأجزاء"))final.TrySetResult(status);};
        session.Caption+=c=>{if(c.Text.Contains("مكان صغير"))shown.TrySetResult(c);};session.Trace+=trace.Add;
        await session.ProcessAsync(Frame.Blank(640,400));at=150;await session.ProcessAsync(Frame.Blank(640,400));
        var caption=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.Null(caption.Panel);Assert.Equal(area.Output,caption.Output);
        Assert.Contains("A small place that sells food and drinks.",engine.Requested);Assert.DoesNotContain(reader.Source.Text,engine.Requested);Assert.DoesNotContain("UNKNOWN VENUE",caption.Text);
        Assert.StartsWith("تُعرض 2 أجزاء",await final.Task.WaitAsync(TimeSpan.FromSeconds(3)));Assert.Contains(trace,t=>t.Stage=="rejected_output"&&t.Translation=="UNKNOWN VENUE");
    }
    [Fact]public void MapWrapsStayTogetherAndRecordedIconFragmentsAreNotSentAsWords()
    {
        Assert.Equal(new[]{"MEET DRE'QUÅN","Jason only","Help Dre'Quan enact his plan to get back at DWNPLY."},MapTextPieces.Split("n MEET DRE'QUÅN\nJ Jason only\nHelp Dre'Quan enact his plan to get\nback at DWNPLY."));
    }
    [Fact]public async Task RecordedDamagedFirstSpeakerIsCanonicalFromTheFirstFrame()
    {
        long at=0;var sender=new FakeSender();var engine=new SpeakerEngine();
        var pipeline=new SubtitlePipeline(new FakeReader("Nason: Yeah. yeah maybe some other time.","Jason: Yeah, yeah maybe some other time."),engine,sender,clock:()=>at){GuardDamagedRereads=true,KeepRapidReplies=true,MinimumDisplayMs=700};
        await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();at=230;await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();
        Assert.Equal("جيسون: نعم، ربما في وقت آخر.",Assert.Single(sender.Sent));Assert.Single(engine.Requested);Assert.DoesNotContain('\n',sender.Sent[^1]);
    }
    [Fact]public async Task RecordedPunctuationInDriverLabelDoesNotBecomeANewSpeaker()
    {
        long at=0;var engine=new SpeakerEngine();var pipeline=new SubtitlePipeline(new FakeReader("Driver: Who do you think you are?","Dl'iver: Who do you think you are?"),engine,new FakeSender(),clock:()=>at){GuardDamagedRereads=true};
        await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();at=60;await pipeline.ProcessAsync(Frame.Blank(32,32),new());await pipeline.WaitForTranslationsAsync();Assert.Single(engine.Requested);
    }
    [Fact]public async Task FadingFirstTurnDoesNotRepeatTheRemainingLocalReply()
    {
        const string body="Look at me! Look at this neck! My neck is stronger than your thigh, bro!";
        long at=0;var sender=new FakeSender();var p=new SubtitlePipeline(new FakeReader("Jason: How do you not lose that little guy?\nLocal: "+body,"Local: "+body),new TurnsEngine(),sender,clock:()=>at){KeepRapidReplies=true,MinimumDisplayMs=700};
        await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();at=560;await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();
        Assert.Equal("أحد السكان: انظر إليّ!",sender.Sent[^1]);Assert.True(sender.Replaces[^1]);
    }
    [Fact]public void SharedTurnReplacementKeepsDifferentSpeakersNumbersAndNegationDistinct()
    {
        Assert.False(DialogueTurnOverlap.SharesTurn("Jason: We have 1 car.\nLucia: We do not have 2 cars.","Jason: We have 2 cars.\nLucia: We have 2 cars."));
        Assert.False(DialogueTurnOverlap.SharesTurn("Jason: We should leave right now.","Lucia: We should leave right now.\nLocal: Stay right here."));
        Assert.True(DialogueTurnOverlap.SharesTurn("Jason: We should leave right now.\nLucia: I will follow you.","Jason: We should leave right now."));
        Assert.False(DialogueTurnOverlap.SharesTurn("Jason: We should leave right now?","Jason: We should leave right now.\nLucia: I will follow you."));
    }
    [Fact]public void ARecordedPartialPhoneReadKeepsTheCompleteMessageKeyAndGeometry()
    {
        const string full="Getaway vehicle is good Looks like all the rest of the armored cars at that bank";
        const string damaged="Getawav vehicle 's good Lc like all the rest of the armo cars at that bank,";
        var tracker=new PhonePanelTracker();var initial=Page("Sinfrontera",full);tracker.Observe(initial,0);
        var next=tracker.Observe(Page("Sintrontera",damaged),200)!;
        Assert.Equal(full,next.Cells[1].Source);Assert.Equal(initial.Cells[1].Box,next.Cells[1].Box);Assert.Equal("Sinfrontera",next.Cells[0].Source);
    }
    [Theory][InlineData("We do not have the car ready yet.")][InlineData("We have 2 cars ready to go now.")][InlineData("Meet me at the bank later today.")]
    public void NewPhoneContentNegationAndNumbersAreNotReplacedByAnOlderMessage(string next)
    {
        var tracker=new PhonePanelTracker();tracker.Observe(Page("Sinfrontera","We have 1 car ready to go now."),0);
        tracker.Observe(Page("Sinfrontera",next),100);var accepted=tracker.Observe(Page("Sinfrontera",next),250)!;Assert.Contains(accepted.Cells,c=>c.Source==next);
    }
    [Fact]public void ARecognizedContactUpgradesTheEarlierMisspelledHeader()
    {
        var tracker=new PhonePanelTracker();tracker.Observe(Page("Sintrontera","Meet me at the boat later."),0);
        Assert.Equal("Sinfrontera",tracker.Observe(Page("Sinfrontera","Meet me at the boat later."),100)!.Cells[0].Source);
    }
    [Fact]public void AContactHeaderCanRemainVisibleWithoutAllowingEnglishMessageBodies()
    {
        var cache=new Dictionary<string,string>();var name=new PanelCell("Unlisted Friend","",new(.3,.04,.7,.08),"#FFFFFF","#20232A",.03,false,true);
        Assert.Equal("Unlisted Friend",ReadingAreaSession.VisibleCellTranslation(name,cache,null,null,true));
        Assert.Equal("جيسون",ReadingAreaSession.VisibleCellTranslation(name with{Source="Jason"},cache,null,null,true));
        Assert.Empty(ReadingAreaSession.VisibleCellTranslation(name with{Heading=false,Source="Come over here."},cache,null,null,true));
        Assert.Empty(ReadingAreaSession.VisibleCellTranslation(name with{Source="Reminders Notifications"},cache,null,null,true));
        Assert.Empty(ReadingAreaSession.VisibleCellTranslation(name with{Source="FRESHEN UP"},cache,null,null,true));
    }
    [Fact]public async Task UnknownContactRequestRunsAfterTheMessageAndCannotCauseAnEndlessRetry()
    {
        long at=0;var engine=new ContactEngine();var reader=new SpatialReader("Unlisted Friend\nMeet me at home.");using var session=new ReadingAreaSession([ReadingArea.Phone() with{Source=new(0,1,0,1),AutoDetect=false,IntervalMs=16}],()=>reader,engine,()=>at);
        var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear&&c.Text.Contains("قابلني"))shown.TrySetResult(c);};
        await session.ProcessAsync(Light());at=150;await session.ProcessAsync(Light());var caption=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.Contains(caption.Panel!.Cells,c=>c.Heading&&c.Text=="Unlisted Friend");Assert.Equal("Meet me at home.",engine.Requested[0]);
        for(int n=0;n<3;n++){at+=500;await session.ProcessAsync(Light());}Assert.Equal(1,engine.Requested.Count(t=>t=="Unlisted Friend"));
    }
    [Fact]public void HeaderOnlyOcrBlinkIsBoundedAndNeverCarriesIntoAnotherContact()
    {
        var tracker=new PhonePanelTracker();var initial=Page("Jason","We should leave right now.");tracker.Observe(initial,0);
        var header=initial with{Cells=[initial.Cells[0]]};Assert.NotNull(tracker.Observe(header,200));Assert.Null(tracker.Observe(header,1000));
        tracker.Observe(initial,1100);Assert.Null(tracker.Observe(header with{Cells=[header.Cells[0] with{Source="Lucia"}]},1200));
    }
    [Fact]public async Task PhoneAuthorsStayInThePhoneAndDoNotLeakToDialogue()
    {
        long at=0;var reader=new SpatialReader("Sinfrontera\nAndrea: Blueprints and outfits\nGetaway vehicle is good.");
        reader.Source=new([new("Sinfrontera",new(.3,.04,.7,.08)),new("Andrea: Blueprints and outfits",new(.1,.22,.9,.28)),new("Getaway vehicle is good.",new(.1,.4,.9,.46))]);
        var area=ReadingArea.Phone() with{AutoDetect=false,Source=new(0,1,0,1),IntervalMs=16};using var session=new ReadingAreaSession([area],()=>reader,new SpeakerEngine(),()=>at);
        var frame=Light();Assert.True(PhoneReadingEvidence.VerifiedConversation(frame,reader.Source));await session.ProcessAsync(frame);
        var author=reader.Source.Lines[1];Assert.Empty(session.WithoutMessageText(new([author]),new(0,0,1,1)).Lines);
        Assert.Single(session.WithoutMessageText(new([new TextLine("Jason: Let's get moving.",author.Box)]),new(0,0,1,1)).Lines);
        Assert.False(PhoneReadingEvidence.VerifiedConversation(Frame.Blank(400,800),reader.Source));
    }
    [Fact]public void BubbleAndHeaderExpandHorizontallyBeforeTheConversationGrowsTall()
    {
        var p=Page("Sinfrontera","Got a few things to take care of right now, but will get searching later.") with{Cells=[new("Sinfrontera","سينفرونتيرا",new(.4,.02,.58,.06),"#F3F3F3","#20232A",.03,false,true),new("Got a few things to take care of right now, but will get searching later.","لدي بعض الأمور التي يجب أن أنهيها الآن، لكنني سأبدأ البحث لاحقًا.",new(.6,.2,.95,.32),"#287DE0","#FFFFFF",.035,true)]};
        var r=SpatialText.ReflowPhone(p,24);Assert.Equal(p.Width,r.Width);Assert.True(r.Cells[1].Box.Right-r.Cells[1].Box.Left>.6);Assert.Equal(p.Cells[1].Box.Right,r.Cells[1].Box.Right);Assert.True(r.Cells[0].Box.Right-r.Cells[0].Box.Left>.18);Assert.True(r.Height<1000);Assert.Equal(p.Cells[1].Background,r.Cells[1].Background);
    }
    [Fact]public void AFullWidthPhoneHeaderAndBubbleAreNeverNarrowedOrRejected()
    {
        var p=Page("Sinfrontera","Meet me at home later.") with{Cells=Page("Sinfrontera","Meet me at home later.").Cells.Select(c=>c with{Box=c.Box with{Left=0,Right=1}}).ToArray()};
        var result=SpatialText.ReflowPhone(p,24);Assert.All(result.Cells,c=>{Assert.Equal(0,c.Box.Left);Assert.Equal(1,c.Box.Right);});
    }
    [Fact]public void TheRecordedCoolGlyphRepairNeedsAUniqueKnownWordAndPreservesLabels()
    {
        var words=new Words("cool","dog","flight","was","fine");Assert.Equal("Jason: COOL dog.",OcrGlyphRepair.Repair("Jason: COOI dog.",words));Assert.Equal("Driver: Flight was fine.",OcrGlyphRepair.Repair("Driver: FIight was fine.",words));
        Assert.Equal("Nason: I will go.",OcrGlyphRepair.Repair("Nason: I will go.",words));Assert.Equal("Jason: FIB agents.",OcrGlyphRepair.Repair("Jason: FIB agents.",words));Assert.Equal("Jason: COOI dog.",OcrGlyphRepair.Repair("Jason: COOI dog.",new Words("cooi","cool")));Assert.Equal("COOI",OcrGlyphRepair.Repair("COOI",words));
    }
    [Fact]public async Task DialogueStabilityUsesTheImageTimesInsteadOfWaitingForAnotherOcrCycle()
    {
        var clock=new TestClock{Now=0};var engine=new SpeakerEngine();var p=new SubtitlePipeline(new ClockReader(clock),engine,new FakeSender(),new ReadScheduler(maxReuse:1),clock.Read){MinimumStableMs=40};
        await p.ProcessAsync(Frame.Blank(32,32),new(),0);await p.WaitForTranslationsAsync();Assert.Empty(engine.Requested);
        clock.Now=50;await p.ProcessAsync(Frame.Blank(32,32),new(),50);await p.WaitForTranslationsAsync();
        Assert.Single(engine.Requested);Assert.Equal(50,p.LastMetrics!.BeforeRequestMs);
    }
    [Fact]public async Task CpuWaitingAloneCannotConfirmTwoImagesTakenTooCloseTogether()
    {
        var clock=new TestClock{Now=0};var engine=new SpeakerEngine();var p=new SubtitlePipeline(new ClockReader(clock),engine,new FakeSender(),new ReadScheduler(maxReuse:1),clock.Read){MinimumStableMs=40};
        await p.ProcessAsync(Frame.Blank(32,32),new(),0);await p.WaitForTranslationsAsync();clock.Now=500;
        await p.ProcessAsync(Frame.Blank(32,32),new(),20);await p.WaitForTranslationsAsync();Assert.Empty(engine.Requested);
    }
    [Fact]public async Task NewNotificationConfirmsAfterSettleInsteadOfTheFullBackgroundInterval()
    {
        long at=0;var reader=new SpatialReader("Andy\nI will meet you at the store.");var engine=new SpeakerEngine();var area=ReadingArea.Notification() with{AutoDetect=false,Source=new(0,1,0,1),IntervalMs=450};
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at);session.SetTiming(new(SettleMs:120));
        var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);session.Caption+=c=>{if(!c.Clear)shown.TrySetResult(c);};
        await session.ProcessAsync(Light());Assert.Empty(engine.Requested);at=120;await session.ProcessAsync(Light());await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));Assert.NotEmpty(engine.Requested);
    }
    private static PanelLayout Page(string name,string text)=>new(400,800,"phone",null,[new(name,"",new(.3,.04,.7,.08),"#FFFFFF","#20232A",.03,false,true),new(text,"",new(.1,.2,.9,.35),"#FFFFFF","#20232A",.03,true)]);
    private static Frame Light(){var f=Frame.Blank(400,800);Array.Fill(f.Pixels,(byte)235);return f;}
    private static void Paint(Frame frame,TextBox box,byte colour){for(int y=(int)(box.Top*frame.Height);y<(int)Math.Ceiling(box.Bottom*frame.Height);y++)for(int x=(int)(box.Left*frame.Width);x<(int)Math.Ceiling(box.Right*frame.Width);x++){int offset=y*frame.Stride+x*4;frame.Pixels[offset]=frame.Pixels[offset+1]=frame.Pixels[offset+2]=colour;}}
    private sealed class SpatialReader(string source):ITextReader
    {
        public Reading Source=new(source.Split('\n').Select((s,i)=>new TextLine(s,new(.1,.03+i*.13,.9,.08+i*.13))));public string Read(Frame f)=>Source.Text;public Reading ReadSpatial(Frame f)=>Source;
    }
    private sealed class SpeakerEngine:ITextTranslator
    {
        public readonly List<string> Requested=[];public Task<string> TranslateAsync(string text,CancellationToken token=default){Requested.Add(text);return Task.FromResult(text.StartsWith("Nason")?"Nason: نعم، ربما في وقت آخر.":text.StartsWith("Jason")?"جيسون: نعم، ربما في وقت آخر.":"ترجمة عربية سليمة.");}
    }
    private sealed class MapEngine:ITextTranslator,IRejectedTranslationDiagnostics
    {
        public readonly List<string> Requested=[];public string? RejectedOutput(string source)=>source=="UNKNOWN VENUE"?"UNKNOWN VENUE":null;
        public Task<string> TranslateAsync(string text,CancellationToken token=default){Requested.Add(text);return text=="UNKNOWN VENUE"?Task.FromException<string>(new TranslatorException(TranslatorStatus.OutputRejected)):Task.FromResult(text=="FEATURES"?"الميزات":"مكان صغير يبيع الطعام والشراب.");}
    }
    private sealed class TurnsEngine:ITextTranslator{public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult(source.StartsWith("Jason:")?"جيسون: كيف لا تفقده؟\nأحد السكان: انظر إليّ!":"أحد السكان: انظر إليّ!");}
    private sealed class Words(params string[] words):ISpellDictionary{public bool Contains(string word)=>words.Contains(word,StringComparer.OrdinalIgnoreCase);}
    private sealed class ClockReader(TestClock clock):ITextReader{public string Read(Frame frame){clock.Now+=31;return "Jason: Hold the door.";}}
    private sealed class ContactEngine:ITextTranslator{public readonly List<string> Requested=[];public Task<string> TranslateAsync(string text,CancellationToken token=default){Requested.Add(text);return text=="Unlisted Friend"?Task.FromException<string>(new TranslatorException(TranslatorStatus.OutputRejected)):Task.FromResult("قابلني في المنزل.");}}
    private sealed class RejectFirstObjective:ITextTranslator{public readonly List<string> Requested=[];public Task<string> TranslateAsync(string text,CancellationToken token=default){Requested.Add(text);return text.EndsWith("1.")?Task.FromException<string>(new TranslatorException(TranslatorStatus.OutputRejected)):Task.FromResult("التقط الطرد من كشك سيليريكا الثاني.");}}
    private sealed class SlowCarEngine:ITextTranslator{public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);public readonly TaskCompletionSource<string> Release=new(TaskCreationOptions.RunContinuationsAsynchronously);public Task<string> TranslateAsync(string text,CancellationToken token=default){if(text.StartsWith("Wait for")){Started.TrySetResult();return Release.Task;}return Task.FromResult("سآتي للقائك.");}}
}
