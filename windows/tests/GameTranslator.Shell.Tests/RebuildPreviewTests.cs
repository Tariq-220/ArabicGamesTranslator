// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
using GameTranslator.Core;
using GameTranslator.Shell;
namespace GameTranslator.Shell.Tests;
public class RebuildPreviewTests
{
    [Fact]public void UpgradeCapturesTheUsersCurrentLayoutOnceWithoutResettingIt()
    {
        var store=new MemoryStore();foreach(var key in new[]{"v024-rebuild-areas","dialogue-and-message-isolation-v1","readable-message-fonts-v1","phone-identity-fixed-size-v1"})store.Save(key,true);
        using var controller=AppControllerTests.Make(store:store);var phone=ReadingArea.Phone() with{FontSize=35,Source=new(.145,.857,.42,.735),Output=new(.1,.8,.05,.35)};controller.ReadingAreas=[phone];
        controller.Settings=controller.Settings with{Region=new(.717,.906,.094,.896),Style=controller.Settings.Style with{FontSize=33,Appearance=new(MatchSize:false)}};
        var before=controller.CaptureReadingLayout();controller.PrepareRebuildAreas();Assert.Equal(before.Areas,controller.ReadingBaseline.Areas);Assert.Equal(phone,controller.ReadingAreas.Single());Assert.Equal(before.Areas[0].Source,controller.Settings.Region);
        controller.ReadingAreas=[phone with{FontSize=30}];controller.PrepareRebuildAreas();Assert.Equal(35,controller.ReadingBaseline.Areas.Single(a=>a.Id==phone.Id).FontSize);
    }
    [Fact]public void DisabledCardReportsStoppedAndRecordsItsConfigurationTransition()
    {
        using var controller=AppControllerTests.Make();var area=ReadingArea.Instructions();var traces=new List<AreaTrace>();controller.AreaTraceObserved+=traces.Add;
        controller.ReadingAreas=[area];controller.ReadingAreas=[area with{Enabled=false}];
        Assert.Contains("موقوفة",controller.ReadingAreaStatus(area.Id));
        Assert.Equal(new[]{"enabled","disabled"},traces.Where(t=>t.AreaId==area.Id).Select(t=>t.Stage));
        Assert.False(controller.ReadingAreas.Single().Enabled);
    }
    [Fact]public void UserBaselineCapturesCurrentLayoutAndSurvivesLaterEdits()
    {
        var store=new MemoryStore();using var controller=AppControllerTests.Make(store:store);
        var phone=ReadingArea.CarPhone() with{FontSize=31,Background=63,Source=new(.2,.8,.5,.9)};
        controller.ReadingAreas=[phone];var saved=controller.ReadingBaseline;
        controller.ReadingAreas=[phone with{FontSize=20,Source=new(.1,.9,.1,.4)}];
        Assert.Equal(phone,controller.ReadingBaseline.Areas.Single(a=>a.Id==phone.Id));
        controller.SaveReadingBaseline(controller.CaptureReadingLayout());Assert.Equal(20,controller.ReadingBaseline.Areas.Single(a=>a.Id==phone.Id).FontSize);
        Assert.NotEqual(saved,controller.ReadingBaseline);
    }

    [Fact]
    public async Task DialogueOnlySkipsAuxiliaryOcrAndRestoresEnabledCardsWithOriginalTiming()
    {
        int dialogueReads=0, areaReads=0, readers=0;
        var services=new FakeServices{ReaderFactory=()=>new CountingReader(
            ++readers==1?()=>Interlocked.Increment(ref dialogueReads):()=>Interlocked.Increment(ref areaReads))};
        var store=new MemoryStore();
        using var controller=AppControllerTests.Make(services,store);
        controller.Settings=controller.Settings with{VideoSource=VideoSourceType.DesktopScreen,SourceLanguage="en",TargetLanguage="ar"};
        var map=ReadingArea.MapCard();
        var disabled=ReadingArea.BikePhone();
        controller.ReadingAreas=[map,disabled];
        var original=controller.ReadingAreas.ToArray();
        var timing=controller.Timing;
        controller.DialogueCardsOnly=true;
        await controller.StartAsync();
        var frame=Frame.Blank(300,200);
        controller.FeedFrame(frame);
        for(int attempt=0;attempt<100&&Volatile.Read(ref dialogueReads)==0;attempt++)await Task.Delay(10);
        Assert.True(Volatile.Read(ref dialogueReads)>0);
        Assert.Equal(1,readers);
        Assert.Equal(0,Volatile.Read(ref areaReads));

        controller.DialogueCardsOnly=false;
        for(int attempt=0;attempt<100&&Volatile.Read(ref areaReads)==0;attempt++){
            controller.FeedFrame(frame);
            await Task.Delay(10);
        }
        Assert.True(Volatile.Read(ref areaReads)>0);
        Assert.Equal(original,controller.ReadingAreas.ToArray());
        Assert.Equal(timing,controller.Timing);
        controller.DialogueCardsOnly=true;
        Assert.True(store.Load<bool>("dialogue-cards-only"));
    }

    private sealed class CountingReader(Action read):ITextReader
    {
        public string Read(Frame frame){read();return "";}
    }

    [Theory][InlineData(false)][InlineData(true)]
    public async Task SpatialOcrReachesVisiblePhoneAndMissionThroughTheActualLocalOrDeepLQueue(bool deepL)
    {
        var services=new FakeServices{ReaderFactory=()=>new IndependentRegions()};
        using var controller=AppControllerTests.Make(services);controller.Settings=controller.Settings with{VideoSource=GameTranslator.Shell.VideoSourceType.DesktopScreen,SourceLanguage="en",TargetLanguage="ar"};
        using var http=new HttpClient(new ArabicService());controller.SessionTranslator=deepL?new GameTranslator.Translation.DeepLTranslator("test:fx",null,http,validateArabic:true):new GameTranslator.Translation.LocalBridgeTranslator("quickmt","test",http);
        var phone=ReadingArea.Phone() with{AutoDetect=false,Source=new(.1,.9,.6,.95)};var mission=ReadingArea.Instructions();controller.ReadingAreas=[phone,mission];controller.Timing=new(60,10,16,0,100);
        var visible=new System.Collections.Concurrent.ConcurrentDictionary<string,AreaCaption>();var traces=new System.Collections.Concurrent.ConcurrentBag<AreaTrace>();controller.AreaCaptionShown+=c=>{if(!c.Clear)visible[c.Id]=c;};controller.AreaTraceObserved+=traces.Add;
        await controller.StartAsync();for(int n=0;n<50&&visible.Count<2;n++){var frame=Frame.Blank(300,600);Array.Fill(frame.Pixels,(byte)235);services.Streams.Single().Emit(frame);await Task.Delay(40);}
        Assert.True(visible.ContainsKey(phone.Id));Assert.True(visible.ContainsKey(mission.Id));Assert.Equal("phone",visible[phone.Id].Panel!.Kind);Assert.Contains("اتبع",visible[mission.Id].Text);Assert.DoesNotContain(traces,t=>t.AreaId==mission.Id&&t.Source.Contains("Hello from home"));Assert.Contains(traces,t=>t.Stage=="shown");controller.Stop();
    }
    private sealed class IndependentRegions:ITextReader
    {
        public string Read(Frame f)=>ReadSpatial(f).Text;
        public Reading ReadLines(Frame f,bool deep)=>ReadSpatial(f);
        public Reading ReadSpatial(Frame f)=>f.Height>f.Width?new([new("Jason",new(.35,.04,.65,.08)),new("Hello from home.",new(.1,.2,.8,.3))]):f.Height<f.Width*.3?new([new("Follow the marked road.",new(.1,.1,.9,.8))]):Reading.Empty;
    }
    private sealed class ArabicService:System.Net.Http.HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){using var doc=System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));var inputs=doc.RootElement.GetProperty("text").EnumerateArray().Select(x=>x.GetString()).ToArray();return new(System.Net.HttpStatusCode.OK){Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(new{translations=inputs.Select(x=>new{text=x=="Follow the marked road."?"اتبع الطريق المحدد.":"مرحبًا من المنزل."})}))};}
    }
    [Fact]public void PreviewCoalescesFramesAndDoesNotStartTranslation()
    {
        var services=new FakeServices();var pending=new ConcurrentQueue<Action>();
        using var controller=new AppController(services,new MemoryStore(),new MemorySettings(),new FakeSleep(),Localizer.ForLanguage("en"),pending.Enqueue);
        var frameCount=0;controller.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(AppController.LastFrame))frameCount++;};
        controller.StartSourcePreview();Assert.False(controller.IsRunning);Assert.True(services.Streams.Single().Started);
        Frame? last=null;for(var n=0;n<100;n++){last=Frame.Blank(16,9);services.Streams.Single().Emit(last);}
        while(pending.TryDequeue(out var action))action();
        Assert.Equal(1,frameCount);Assert.Same(last,controller.LastFrame);
        controller.StopSourcePreview();Assert.False(services.Streams.Single().Started);
    }
    [Fact]public void RegionMigrationRunsOnceAndKeepsKeysAndLaterEdits()
    {
        var store=new MemoryStore();store.Save("sentinel-api-key","retained");
        using var controller=AppControllerTests.Make(store:store);
        controller.PrepareRebuildAreas();Assert.Equal(new CropRegion(.80,.97,.10,.90),controller.Settings.Region);
        controller.Settings=controller.Settings with{Region=new(.4,.6,.2,.8)};
        controller.PrepareRebuildAreas();Assert.Equal(new CropRegion(.4,.6,.2,.8),controller.Settings.Region);Assert.Equal("retained",store.Load<string>("sentinel-api-key"));
    }

    [Fact]
    public void QuickDialogueRaisesCaptureOnlyWithDialogueOnlyAndKeepsSavedTiming()
    {
        var store=new MemoryStore();
        var services=new FakeServices();
        var timing=new ReadingTiming(CaptureFps:12,PreviewFps:10,AreaReadMs:400,SettleMs:155);
        using(var controller=AppControllerTests.Make(services,store))
        {
            controller.Timing=timing;
            Assert.False(controller.QuickDialogue);
            controller.QuickDialogue=true;
            Assert.Equal(12,services.CaptureFrameRate);
            controller.DialogueCardsOnly=true;
            Assert.Equal(30,services.CaptureFrameRate);
            Assert.Equal(timing,controller.Timing);
        }
        using var restored=AppControllerTests.Make(services,store);
        Assert.True(restored.QuickDialogue);
        Assert.True(restored.DialogueCardsOnly);
        restored.QuickDialogue=false;
        Assert.Equal(12,services.CaptureFrameRate);
        Assert.Equal(timing,restored.Timing);
    }
    [Fact]public void IndependentTimingSurvivesRestartWithoutChangingApiOrLayout(){var store=new MemoryStore();store.Save("sentinel-api-key","kept");var expected=new ReadingTiming(60,30,16,100,100,true,250);using(var controller=AppControllerTests.Make(store:store)){var before=controller.Settings.Region;controller.Timing=expected;Assert.Equal(before,controller.Settings.Region);}using(var restored=AppControllerTests.Make(store:store)){Assert.Equal(expected,restored.Timing);Assert.Equal("kept",store.Load<string>("sentinel-api-key"));}}
    [Fact]public void ExistingFasterPresetKeepsItsOriginalDisplayDelayOnTimingMigration(){var store=new MemoryStore();store.Save("FasterPresentation",true);store.Save("FastCaptureEnabled",true);using var controller=AppControllerTests.Make(store:store);Assert.Equal(80,controller.Timing.SettleMs);Assert.Equal(450,controller.Timing.MinimumDisplayMs);Assert.Equal(25,controller.Timing.CaptureFps);}
    [Fact]public void SpeedExperimentRestoresTheUsersExactTimingAfterRestart(){var store=new MemoryStore();store.Save("sentinel-api-key","kept");var original=new ReadingTiming(12,30,250,180,500,true,400);using(var controller=AppControllerTests.Make(store:store)){controller.Timing=original;var area=controller.Settings.Region;controller.SpeedBoostEnabled=true;Assert.Equal(40,controller.Timing.SettleMs);Assert.Equal(20,controller.Timing.CaptureFps);Assert.Equal(150,controller.Timing.AreaReadMs);Assert.Equal(original.GoneMs,controller.Timing.GoneMs);Assert.Equal(area,controller.Settings.Region);}using(var restored=AppControllerTests.Make(store:store)){Assert.True(restored.SpeedBoostEnabled);restored.SpeedBoostEnabled=false;Assert.Equal(original,restored.Timing);Assert.Equal("kept",store.Load<string>("sentinel-api-key"));}}
 [Fact]public void MessageFontMigrationPreservesGeometryAndCustomFontsAndRunsOnce(){var store=new MemoryStore();using var controller=AppControllerTests.Make(store:store);var phone=ReadingArea.Phone() with{Source=new(.1,.9,.4,.8),Appearance=new(Font:"noto"),FontSize=22};var notice=ReadingArea.Notification() with{Appearance=new(Font:"cairo")};controller.ReadingAreas=[phone,notice];controller.PrepareRebuildAreas();var changed=controller.ReadingAreas.Single(a=>a.Id==phone.Id);Assert.Equal(phone.Source,changed.Source);Assert.Equal(phone.Output,changed.Output);Assert.Equal("tajawal",changed.Appearance!.Font);Assert.Equal(28,changed.FontSize);Assert.Equal("cairo",controller.ReadingAreas.Single(a=>a.Id==notice.Id).Appearance!.Font);controller.ReadingAreas=[changed with{Appearance=new(Font:"noto")},notice];controller.PrepareRebuildAreas();Assert.Equal("noto",controller.ReadingAreas.Single(a=>a.Id==phone.Id).Appearance!.Font);}
 [Fact]public void DialogueSizeAndMenuIsolationMigrationRunsOnceAndKeepsPositions(){var store=new MemoryStore();using var c=AppControllerTests.Make(store:store);var menu=ReadingArea.Menu();var map=ReadingArea.MapCard();var phone=ReadingArea.Phone();c.ReadingAreas=[menu,map,phone];c.PrepareRebuildAreas();Assert.False(c.Settings.Style.Appearance!.MatchSize);Assert.Equal(phone.Source,c.ReadingAreas.Single(a=>a.Id==phone.Id).Source);Assert.True(c.ReadingAreas.Single(a=>a.Id==phone.Id).Enabled);Assert.All(c.ReadingAreas.Where(a=>a.Kind is ReadingAreaKind.Menu or ReadingAreaKind.MapCard),a=>Assert.False(a.Enabled));c.Settings=c.Settings with{Style=c.Settings.Style with{Appearance=c.Settings.Style.Appearance with{MatchSize=true}}};c.PrepareRebuildAreas();Assert.True(c.Settings.Style.Appearance!.MatchSize);}
 [Fact]public void FixedTextMigrationPreservesManualGeometryFontAndSizeAndRunsOnce(){var store=new MemoryStore();store.Save("v024-rebuild-areas",true);store.Save("dialogue-and-message-isolation-v1",true);using var c=AppControllerTests.Make(store:store);var phone=ReadingArea.Phone() with{FontSize=35,Source=new(.12,.87,.35,.775),Appearance=new(Font:"cairo",MatchSize:true)};c.ReadingAreas=[phone];c.Settings=c.Settings with{Style=c.Settings.Style with{FontSize=31}};c.PrepareRebuildAreas();var after=c.ReadingAreas.Single();Assert.Equal(phone.Source,after.Source);Assert.Equal(phone.Output,after.Output);Assert.Equal(35,after.FontSize);Assert.Equal("cairo",after.Appearance!.Font);Assert.False(after.Appearance.MatchSize);Assert.False(c.Settings.Style.Appearance!.MatchSize);Assert.Equal(31,c.Settings.Style.FontSize);c.ReadingAreas=[after with{Appearance=after.Appearance with{MatchSize=true}}];c.PrepareRebuildAreas();Assert.True(c.ReadingAreas.Single().Appearance!.MatchSize);}

}
