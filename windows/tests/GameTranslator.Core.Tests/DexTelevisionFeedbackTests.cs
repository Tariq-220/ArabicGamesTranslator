// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core.Tests;

public sealed class DexTelevisionFeedbackTests
{
    [Fact]
    public void DialoguePresetKeepsOriginalFontColorsAndEditedRectangles()
    {
        var original = new ReadingArea("dialogue", "Dialogue", ReadingAreaKind.Dialogue,
            new(.72,.86,.10,.90), new(.60,.75,.14,.85), FontSize: 23, Background: 70,
            Appearance: new(Font:"cairo", Backdrop:"game", Position:"above", SpeakerColor:"#70DDE7"), OcrReader:"paddle");
        var edited = original with { Source = new(.70,.85,.12,.87), Output = new(.59,.70,.10,.90) };
        var cover = edited.WithDialoguePresentation(original, DialoguePresentationPreset.CoverOriginal);
        Assert.Equal(("cairo", "game", "cover", "center", 100), (cover.Appearance?.Font,cover.Appearance?.Backdrop,cover.Appearance?.Position,cover.Appearance?.Vertical,cover.Background));
        Assert.Equal("#70DDE7",cover.Appearance?.SpeakerColor);
        Assert.Equal(edited.Source,cover.Source);
        Assert.Equal(edited.Output,cover.Output);
        Assert.Equal("paddle",cover.OcrReader);
        var bare = cover.WithDialoguePresentation(original, DialoguePresentationPreset.OutlineAbove);
        Assert.Equal(("cairo","none","above",0),(bare.Appearance?.Font,bare.Appearance?.Backdrop,bare.Appearance?.Position,bare.Background));
        Assert.True(bare.Appearance?.Outline);
        Assert.False(bare.Appearance?.MatchSize);
        Assert.Equal(32,bare.FontSize);
        var rounded=cover.WithDialoguePresentation(original,DialoguePresentationPreset.RoundedAbove);
        Assert.Equal(original.FontSize,rounded.FontSize);
        Assert.Equal(original.Background,rounded.Background);
        Assert.Equal(original.Appearance?.MatchSize,rounded.Appearance?.MatchSize);
        Assert.Equal(edited,bare.WithDialoguePresentation(original, DialoguePresentationPreset.Personal));
    }

    [Fact]
    public void OpaqueCoverGivesWrappedArabicRoomAndKeepsTheOriginalCoveredAtScreenEdge()
    {
        var source=new TextBox(.37,.925,.63,.973);
        var style=new SubtitleStyle(FontSize:40,Background:100,
            Appearance:new(Position:"cover",Vertical:"center",MatchSize:false));
        const string text="لوسيا: افتح الباب وأحضر كل المعدات من الغرفة قبل أن نتأخر.\nجيسون: حاضر، خليني أرجع للسيارة وأجيب لك المفتاح بعد.";
        var output=CaptionSizing.FitOpaqueCover(source,text,style,.025);
        Assert.True(output.Left<=source.Left&&output.Right>=source.Right);
        Assert.True(output.Top<=source.Top&&output.Bottom>=source.Bottom);
        Assert.InRange(output.Bottom,source.Bottom,1);
        Assert.True(output.Bottom-output.Top>.13);
        Assert.Equal(source,CaptionSizing.FitOpaqueCover(source,text,style with{Background=70},.025));
        Assert.Equal(source,CaptionSizing.FitOpaqueCover(source,text,style with{Appearance=style.Appearance! with{Position="above"}},.025));
    }

    [Fact]
    public void MapCoverIncludesRecognizedLineEdgesEvenWhenWordBoxesAreIncomplete()
    {
        var frame=Frame.Blank(700,400);
        var body=new TextLine("Find the weapons and cooking equipment",new(.08,.25,.78,.34),
            Words:[new("Find",new(.09,.27,.19,.315))]);
        var reading=new Reading([body,new("$14,600",new(.85,.25,.95,.34))]);
        var standalone=SourceCardLayout.BuildMapOverlay(frame,new([body]),null);
        var cell=Assert.Single(standalone.Cells);
        Assert.True(cell.Box.Right>=.78);
        Assert.True(cell.Box.Bottom>=.34);
        var withValue=SourceCardLayout.BuildMapOverlay(frame,reading,null);
        Assert.True(Assert.Single(withValue.Cells).Box.Right<.85);
    }

    [Fact]
    public void ANewMapHeadingWithReadableBodyInvalidatesTheOldTaskButSmallOcrJitterDoesNot()
    {
        PanelLayout Map(string title,string body) => new(500,300,"map",null,[
            new(title,"",new(.1,.1,.75,.15),"#161C28","#FFFFFF",.05,Heading:true),
            new(body,"",new(.1,.2,.75,.32),"#161C28","#FFFFFF",.04)
        ]);
        var old=Map("RANDY'S WISH LIST","Pick up the supplies from Randy.");
        Assert.True(ReadingAreaSession.ConfirmedMapSelectionChange(old,Map("TAKE OUT KITTY LITTER","Find the cooking equipment in Rockridge.")));
        Assert.False(ReadingAreaSession.ConfirmedMapSelectionChange(old,Map("RANDY'S W1SH LIST","Pick up the supplies from Randy.")));
        Assert.False(ReadingAreaSession.ConfirmedMapSelectionChange(old,Map("TAKE OUT KITTY LITTER","")));
    }

    [Fact]
    public async Task ProvenMapSelectionClearsTheVisibleTaskBeforeWaitingForTheNewProviderResult()
    {
        static Reading Read(string title,string body)=>new([
            new(title,new(.08,.10,.80,.15)),
            new(body,new(.08,.22,.85,.35)),
            new("GOAL",new(.08,.51,.33,.58)),
            new("$14,600",new(.72,.51,.94,.58))
        ]);
        var before=Read("MEET WITH ABE","Follow the old trail near the harbor.");
        var after=Read("TAKE OUT KITTY LITTER","Find the cooking equipment inside the lab.");
        var reader=new MutableMapReader{Current=before};
        var engine=new DelayedMapEngine();
        var frame=Frame.Blank(480,320);
        var area=ReadingArea.MapCard() with {MapStyle="overlay",Source=new(0,1,0,1),IntervalMs=16};
        long at=100;
        using var session=new ReadingAreaSession([area],()=>reader,engine,()=>at,game:"GTA6"){ReuseIdenticalFrames=false};
        session.SetTiming(new(SettleMs:0));
        var first=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cleared=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var latest=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Caption+=caption=>{
            if(caption.Clear)cleared.TrySetResult();
            else if(caption.Text.Contains("قديم"))first.TrySetResult();
            else if(caption.Text.Contains("الجديدة"))latest.TrySetResult();
        };
        await session.ProcessAsync(frame);
        await first.Task.WaitAsync(TimeSpan.FromSeconds(3));
        session.SetTiming(new(SettleMs:200));
        reader.Current=after;at=300;
        await session.ProcessAsync(frame);
        await cleared.Task.WaitAsync(TimeSpan.FromSeconds(3));
        // If the canceled previous task is just finishing, the next frame may
        // trigger the new task. In either case old text must already be cleared.
        Assert.False(latest.Task.IsCompleted);
        engine.ReleaseNew.TrySetResult();
        for(int n=0;n<12&&!latest.Task.IsCompleted;n++){
            at+=30;await session.ProcessAsync(frame);await Task.Delay(15);
        }
        await latest.Task.WaitAsync(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void NewMapProgressIsNotMistakenForLineWrapping()
    {
        PanelLayout Map(string body)=>new(400,160,"map",null,[
            new("RANDY'S WISH LIST","",new(.1,.1,.8,.15),"#161C28","#FFFFFF",.05,Heading:true),
            new(body,"",new(.1,.23,.8,.45),"#161C28","#FFFFFF",.04)
        ]);
        var prior=Map("Collect the special vehicles and return them to the main showroom. 11/19");
        Assert.False(ReadingAreaSession.SameMapProse(prior,Map("Collect the special vehicles and return them to the main showroom. 12/19")));
    }

    [Fact]
    public async Task SameMapDescriptionRewrappedRenewsWithoutReflowOrClear()
    {
        var title=new TextLine("RANDY'S WISH LIST",new(.08,.1,.70,.15));
        var initial=new Reading([title,new("Collect the special vehicles and return them to the main showroom.",new(.08,.23,.86,.33))]);
        var rewrapped=new Reading([title,new("Collect the special vehicles and return",new(.08,.23,.85,.28)),
            new("them to the main showroom.",new(.08,.29,.68,.35))]);
        var reader=new MutableMapReader{Current=initial};
        var frame=Frame.Blank(480,320);
        var area=ReadingArea.MapCard() with{MapStyle="overlay",Source=new(0,1,0,1),IntervalMs=16,DurationMs=1200};
        long at=100;
        using var session=new ReadingAreaSession([area],()=>reader,new DelayedMapEngine(),()=>at,game:"GTA6");
        session.SetTiming(new(SettleMs:0));
        var captures=new System.Collections.Concurrent.ConcurrentQueue<AreaCaption>();
        var first=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Caption+=caption=>{captures.Enqueue(caption);if(!caption.Clear)first.TrySetResult();};
        await session.ProcessAsync(frame);
        await first.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var firstCaption=captures.First();
        reader.Current=rewrapped;
        for(int n=0;n<4;n++){at+=650;await session.ProcessAsync(frame);await Task.Delay(15);}
        Assert.True(captures.Count>=3);
        Assert.All(captures,message=>{
            Assert.False(message.Clear);
            Assert.True(firstCaption.Panel!.Cells.SequenceEqual(message.Panel!.Cells));
        });
    }

    private sealed class MutableMapReader:ITextReader
    {
        public required Reading Current {get;set;}
        public string Read(Frame frame)=>Current.Text;
        public Reading ReadSpatial(Frame frame)=>Current;
    }

    private sealed class DelayedMapEngine:ITextTranslator
    {
        public TaskCompletionSource ReleaseNew {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string> TranslateAsync(string text,CancellationToken ct=default)
        {
            if(text.Contains("equipment")){
                await ReleaseNew.Task.WaitAsync(ct);
                return "وجدنا المعدات الجديدة في المختبر.";
            }
            return "نتبع المسار القديم قرب الميناء.";
        }
    }

    [Fact]
    public void NotificationUsesRoundedAlphaPlateAndHonorsBelowWithoutChangingItsText()
    {
        var roi=new TextBox(.65,.52,.98,.75);
        var notice=new PanelLayout(350,140,"notification",null,[
            new("Jason","جيسون",new(.1,.12,.8,.24),"#D6EEF1","#325583",.10,Heading:true),
            new("What are you doing?","ماذا تفعل؟",new(.1,.35,.92,.69),"#D6EEF1","#10172C",.125)
        ]);
        var above=TipReading.PlaceNotice(notice,roi,1920,1080,24,true)!.Value;
        var below=TipReading.PlaceNotice(notice,roi,1920,1080,24,true,below:true)!.Value;
        Assert.True(above.Output.Bottom<.52+.12*.23);
        Assert.True(below.Output.Top>.52+.69*.23);
        Assert.Equal("جيسون",above.Panel.Cells[0].Text);
        Assert.Equal("#325583",above.Panel.Cells[0].Foreground);
        Assert.Equal("ماذا تفعل؟",above.Panel.Cells[1].Text);
        Assert.All(above.Panel.Cells,c=>Assert.InRange(c.Box.Left,.03,.05));
        var png=Convert.FromBase64String(above.Panel.Image!);
        int Number(int n)=>System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(n,4));
        Assert.Equal(6,png[25]);
        using var packed=new MemoryStream(png,41,Number(33));
        using var zlib=new System.IO.Compression.ZLibStream(packed,System.IO.Compression.CompressionMode.Decompress);
        using var raw=new MemoryStream();zlib.CopyTo(raw);
        var pixels=raw.ToArray();
        int width=Number(16),height=Number(20);
        int At(int x,int y)=>y*(width*4+1)+1+4*x+3;
        Assert.Equal(0,pixels[At(0,0)]);
        Assert.Equal(255,pixels[At(width/2,height/2)]);
    }
}
