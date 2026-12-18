// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;
namespace GameTranslator.Core.Tests;

public sealed class DexRegression44Tests
{
    [Fact]
    public void SavingNewLookNeverOverwritesOriginalOrCardSettings()
    {
        var original=ReadingArea.DefaultAppearance(ReadingAreaKind.Dialogue) with{Font="cairo",Backdrop="rounded",Position="above",SpeakerColor="#EEBB99"};
        var now=new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,new(.70,.88,.10,.9),new(.5,.67,.17,.83),
            FontSize:24,Background:61,IntervalMs:113,Appearance:original with{ReviewedOnly=true,Ride=false,CenterOnly=true},OcrReader:"paddle");
        var baseLook=new DialogueStyleSnapshot(24,61,original);
        var bold=DialogueStyleSnapshot.From(now.WithDialoguePresentation(now,DialoguePresentationPreset.OutlineAbove));
        var one=new DialogueStyleSlots().KeepOriginal(baseLook).SaveLook(bold);
        var two=one.KeepOriginal(bold).SaveLook(bold with{FontSize=36});
        Assert.Equal(baseLook,two.Original);
        var restored=two.Original!.ApplyTo(now);
        Assert.Equal(now,restored);
        Assert.Equal(36,two.Saved!.ApplyTo(now).FontSize);
        Assert.True(two.Saved.ApplyTo(now).Appearance?.BoldLabels);
        Assert.Equal("paddle",two.Saved.ApplyTo(now).OcrReader);
    }

    [Fact]
    public void RecognizesTitleCaseAndKeepsTheWordsMissingFromSparseMapOcrGeometry()
    {
        var title=new TextLine("Take Out Kitty Litter",new(.15,.10,.74,.15),Words:[new("Take",new(.15,.10,.24,.15))]);
        var body=new TextLine("Find the barrels and cooking equipment",new(.15,.20,.89,.24),
            Words:[new("Find",new(.15,.20,.22,.24))]);
        var continuation=new TextLine("hidden inside the Rockridge Lab.",new(.15,.27,.85,.31),
            Words:[new("hidden",new(.15,.27,.22,.31))]);
        var reading=new Reading([title,body,continuation]);var frame=Frame.Blank(640,400);
        Assert.True(MapSceneEvidence.CardPresent(frame,reading));
        foreach(var map in new[]{SourceCardLayout.BuildMap(frame,reading),SourceCardLayout.BuildMapOverlay(frame,reading,null)}){
            Assert.Equal("Take Out Kitty Litter",StyledAreaText.Plain(Assert.Single(map.Cells,c=>c.Heading).Source).Trim());
            Assert.Contains(map.Cells,c=>StyledAreaText.Plain(c.Source).Contains("barrels and cooking equipment")&&
                StyledAreaText.Plain(c.Source).Contains("hidden inside the Rockridge Lab"));
        }
    }

    [Fact]
    public async Task EstablishedPhoneYieldsWhenOnlyTheMapControlsAreRecognized()
    {
        long at=100;bool onMap=false;
        var phone=ReadingArea.Phone() with{Id="phone",AutoDetect=false,IntervalMs=16,Source=new(.08,.93,.58,.95)};
        var scene=new Reader(f=>onMap&&f.Height/(double)f.Width>.75?new([
            new TextLine("ADD MARKER X",new(.3,.3,.9,.37)),
            new TextLine("SET DESTINATION A",new(.3,.42,.9,.49)),
            new TextLine("CLOSE MENU B",new(.3,.54,.9,.61))
        ]):Reading.Empty);
        var handset=new Reader(_=>new([new TextLine("Jason",new(.2,.05,.73,.11)),
            new TextLine("Meet me near the main entrance tonight.",new(.10,.29,.91,.36)),
            new TextLine("We can take the truck from here.",new(.2,.54,.94,.62))]));
        using var s=new ReadingAreaSession([phone],()=>scene,new Arabic(),()=>at,game:"GTA6",selectReader:_=>handset);
        s.SetTiming(new(SettleMs:0));
        var result=new ConcurrentQueue<AreaCaption>();s.Caption+=result.Enqueue;
        var frame=Frame.Blank(1000,750);
        Fill(frame,0,0,1000,750,230,230,230);Fill(frame,10,15,130,90,20,20,20);
        await s.ProcessAsync(frame);await Wait(()=>result.Any(c=>!c.Clear));
        onMap=true;at+=480;
        Fill(frame,800,550,150,80,100,70,30);
        await s.ProcessAsync(frame);
        await Wait(()=>result.Any(c=>c.Clear));
        Assert.True(result.Last().Clear);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SmallBlueNoticeNeedsItsOwnMeasuredContentBeforeItCanPublish(bool dialogueOnly)
    {
        var frame=Frame.Blank(480,300);
        Fill(frame,318,222,110,36,225,175,95);
        Assert.Null(SpatialText.FindMessage(frame));Assert.NotNull(SpatialText.FindCompactMessage(frame));
        var card=ReadingArea.Notification() with{AutoDetect=true,Source=new(0,1,0,1),IntervalMs=16};
        long at=100;
        var reader=new Reader(_=>dialogueOnly?new([new("Jason: We need to leave now.",new(.10,.26,.88,.49))]):
            new([new("Jason",new(.20,.14,.73,.30)),new("What are you doing at home?",new(.10,.37,.89,.63))]));
        using var s=new ReadingAreaSession([card],()=>reader,new Arabic(),()=>at);
        s.SetTiming(new(SettleMs:0));
        var result=new ConcurrentQueue<AreaCaption>();s.Caption+=result.Enqueue;
        await s.ProcessAsync(frame);at+=180;await s.ProcessAsync(frame);
        if(dialogueOnly){await Task.Delay(60);Assert.DoesNotContain(result,c=>!c.Clear);}
        else {await Wait(()=>result.Any(c=>!c.Clear));Assert.Equal("notification",result.Last(c=>!c.Clear).Panel?.Kind);}
    }

    private static void Fill(Frame frame,int x,int y,int width,int height,byte b,byte g,byte r)
    {
        for(int yy=y;yy<y+height;yy++)for(int xx=x;xx<x+width;xx++){
            int i=yy*frame.Stride+xx*4;frame.Pixels[i]=b;frame.Pixels[i+1]=g;frame.Pixels[i+2]=r;frame.Pixels[i+3]=255;
        }
    }
    private sealed class Arabic:ITextTranslator
    {
        public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult("قابلني عند المدخل الرئيسي الليلة.");
    }
    private sealed class Reader(Func<Frame,Reading> read):ITextReader
    {
        public string Read(Frame frame)=>ReadSpatial(frame).Text;
        public Reading ReadSpatial(Frame frame)=>read(frame);
    }
    private static async Task Wait(Func<bool> done)
    {
        for(int i=0;i<220&&!done();i++)await Task.Delay(10);
        Assert.True(done());
    }
}
