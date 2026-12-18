using System.Collections.Concurrent;
using GameTranslator.Core;

namespace GameTranslator.Core.Tests;

public class CardPlacementCompatibilityTests
{
    [Fact]
    public void ManualMapAndSpatialMenuKeepBothBoxesAndTheirPreviousAutoMode()
    {
        var manualBox=new CropRegion(.44,.62,.54,.82);
        var defaults=new[]{ReadingArea.MapCard() with {MapStyle="overlay"},ReadingArea.Menu(),ReadingArea.Controls()};
        foreach(var original in defaults){
            var manual=original.WithManualOutput(manualBox);
            Assert.True(manual.ManualOutput);
            Assert.Equal(manualBox,manual.PresentationOutput());
            Assert.Equal(original.Source,manual.Source);
            Assert.Equal(original.MapStyle,manual.MapStyle);
            Assert.Equal(original.SpatialStyle,manual.SpatialStyle);
            Assert.False(manual.UsesSpatialLabels);
            Assert.False(manual.UsesMapOverlay);
            var dialogue=new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,new(),new());
            var roundTrip=ReadingLayout.Import(new ReadingLayout(1,[dialogue,manual]).Export()).Areas[1];
            Assert.Equal(manual.Validate(),roundTrip);
            var back=roundTrip with{ManualOutput=false};
            Assert.Equal(manualBox,back.Output);
            Assert.Equal(original.UsesMapOverlay,back.UsesMapOverlay);
            Assert.Equal(original.UsesSpatialLabels,back.UsesSpatialLabels);
        }
    }

    [Fact]
    public void SavedLegacyAutoValuesRemainAutoAndDialogueManualSurvivesStyleModel()
    {
        var old=ReadingArea.MapCard() with {MapStyle="overlay"};
        var bytes=System.Text.Json.JsonSerializer.Serialize(old);
        Assert.DoesNotContain("ManualOutput",bytes);
        var restored=System.Text.Json.JsonSerializer.Deserialize<ReadingArea>(bytes)!;
        Assert.Equal(old.Source,restored.PresentationOutput());
        var manual=new CropRegion(.25,.35,.15,.75);
        var dialogue=new ReadingArea("d","d",ReadingAreaKind.Dialogue,old.Source,old.Output,Appearance:new(Position:"above"));
        var edited=dialogue.WithManualOutput(manual);
        Assert.Equal(manual,edited.PresentationOutput());
        Assert.Equal("custom",edited.Appearance!.Position);
        Assert.Equal(old.Source,edited.Source);
    }

    private sealed class Reader(Func<Reading> read):ITextReader
    {
        public string Read(Frame frame)=>read().Text;
        public Reading ReadSpatial(Frame frame)=>read();
    }

    private sealed class GatedEngine:ITextTranslator
    {
        public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Cancelled=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Result=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string> TranslateAsync(string source,CancellationToken token=default)
        {
            using var registration=token.Register(()=>Cancelled.TrySetResult());
            Started.TrySetResult();
            await Result.Task.WaitAsync(TimeSpan.FromSeconds(4));
            return "هذه ترجمة الاختيار السابق.";
        }
    }

    [Fact]
    public async Task LeavingMenuCancelsLateResultWithoutTreatingOneUnreadFrameAsExit()
    {
        long at=0;bool visible=true;
        var menu=ReadingArea.Menu() with { AutoDetect=false,Structured=false,SpatialStyle="legacy",IntervalMs=16 };
        var engine=new GatedEngine();
        var events=new ConcurrentQueue<AreaCaption>();
        using var session=new ReadingAreaSession([menu],()=>new Reader(()=>visible?Reading.FromText("Inspect the rare collectible."):Reading.Empty),engine,()=>at);
        session.SetTiming(new(SettleMs:0,GoneMs:250));
        session.Caption+=events.Enqueue;
        var frame=Frame.Blank(320,240);
        await session.ProcessAsync(frame);
        await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        visible=false;at=100;await session.ProcessAsync(frame);
        Assert.False(engine.Cancelled.Task.IsCompleted);
        at=400;await session.ProcessAsync(frame);
        await engine.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(events.Last().Clear);
        engine.Result.TrySetResult();
        await Task.Delay(70);
        Assert.DoesNotContain(events,item=>!item.Clear);
    }
}
