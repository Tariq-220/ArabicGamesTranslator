// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;

namespace GameTranslator.Core.Tests;

public sealed class SpatialReadingAreaTests
{
    [Fact]
    public void HorizontalControlsRenderAboveTheNativeRow()
    {
        var first=new TextBox(.58,.91,.68,.94);
        var second=new TextBox(.75,.91,.83,.94);
        var reading=new Reading([new("SELECT",first),new("BACK",second)]);
        var panel=SpatialLabelLayout.Build(Frame.Blank(1000,600),reading,reading,new(0,0,1,1),1000,600,
            cover:false,kind:ReadingAreaKind.Controls);
        Assert.Equal(2,panel.Cells.Count);
        Assert.All(panel.Cells,cell=>Assert.True(cell.Box.Bottom<first.Top));
    }

    [Fact]
    public void CheatDescriptionUsesParagraphBelowEnglishAndLeavesNativeRowsClean()
    {
        var frame=Flat();
        var reading=new Reading([
            new("PROGRESS / CHEATS",new(.02,.03,.20,.05)),
            new("PLAYER",new(.06,.08,.14,.10)),
            new("6 Raise Wanted Level",new(.045,.31,.20,.34)),
            new("Raises your wanted level across the",new(.62,.27,.87,.30)),
            new("map.",new(.62,.31,.68,.34))]);
        var menu=MenuReading.Select(frame,reading);
        var panel=SpatialLabelLayout.Build(frame,menu,reading,new(0,0,1,1),frame.Width,frame.Height,cover:false);
        var description=Assert.Single(panel.Cells,c=>c.Role=="menu-description");
        Assert.Equal("Raises your wanted level across the map.",description.Source);
        Assert.True(description.Box.Top>=.52);
        var row=Assert.Single(panel.Cells,c=>c.Source=="Raise Wanted Level");
        Assert.True(row.Box.Left>=.20);
    }

    [Fact]
    public void TvUsesGamePictureInsteadOfBlackBarsInWindowCapture()
    {
        var frame=Frame.Blank(960,720);
        for(int y=90;y<630;y++)Array.Fill(frame.Pixels,(byte)140,y*frame.Stride,frame.Stride);
        var picture=CapturePicture.Find(frame);
        Assert.NotNull(picture);
        var original=new AreaCaption("map",1,"وصف",new(.35,.50,.4,.6),24,100,3500);
        var sent=CapturePicture.Project(original,picture.Value);
        Assert.InRange(sent.Output.Top,.297,.302);
        Assert.InRange(sent.Output.Bottom,.498,.502);
    }

    [Fact]
    public void TvRetainsTheSameGlyphHeightWhenWindowAndVideoAspectRatiosDiffer()
    {
        var original=new AreaCaption("menu",1,"القائمة",new(.25,.45,.20,.80),24,0,3500,
            Panel:new(600,400,"map",null,[new("GAME","اللعبة",new(.1,.4,.9,.7),"#141820","#FFFFFF",.08)]));
        var tv=CapturePicture.ForTelevision(original,new(.02,.15,.98,.90));
        var output=tv.Output;
        double width=(output.Right-output.Left)*1920,height=(output.Bottom-output.Top)*1080;
        var panel=tv.Panel!;
        var receiverSize=panel.Cells[0].LineHeight*panel.Height*Math.Min(width/panel.Width,height/panel.Height);
        Assert.InRange(receiverSize,panel.Cells[0].LineHeight*height-.12,panel.Cells[0].LineHeight*height+.12);
    }

    [Fact]
    public void TvClipsOnlyTheMapMaskMarginOutsideTheVideoAndKeepsTheEnglishCovered()
    {
        var original=new AreaCaption("map",1,"وصف",new(.10,.50,.20,.80),24,100,3500,
            Panel:new(600,400,"map",null,[new("MEET WITH ABE","لقاء آبي",new(.1,.30,.9,.50),"#141820","#FFFFFF",.08)]),
            MapMask:true);
        var tv=CapturePicture.ForTelevision(original,new(.04,.18,.96,.82));
        Assert.Equal(0,tv.Output.Top,6);
        Assert.InRange(tv.Output.Bottom,.499,.501);
        Assert.NotNull(tv.Panel!.Image);
        var cell=Assert.Single(tv.Panel.Cells);
        Assert.Equal((.22-.18)/.64,tv.Output.Top+cell.Box.Top*(tv.Output.Bottom-tv.Output.Top),6);
    }

    [Fact]
    public void TipStartsAtActualDarkPanelAfterAnUnrelatedLine()
    {
        var frame=Flat();
        var reading=new Reading([
            new("Text elsewhere",new(.7,.03,.93,.06)),
            new("Missing will impact your score.",new(.09,.22,.60,.26)),
            new("Use combat focus to highlight targets and line up your shot.",new(.09,.28,.73,.32))]);
        var line=Assert.Single(TipReading.Select(frame,reading).Lines);
        Assert.StartsWith("Missing",line.Text);
        var layout=TipReading.Arrange(frame,line,new(0,0,1,1),"ترجمة التلميح",960,540,above:false);
        Assert.NotNull(layout);
        Assert.True(layout.Value.Output.Top>line.Box!.Value.Bottom);
    }

    [Theory]
    [InlineData(false, "none")]
    [InlineData(true, "source")]
    public async Task ControlLabelsKeepNativeGlyphAndUseMeasuredSize(bool cover, string backdrop)
    {
        TextBox glyph = new(.1,.34,.15,.44), label = new(.19,.34,.47,.44);
        var reading = new Reading([
            new("(A) EXIT", glyph.Union(label), LineHeight:.10, Words:[new("(A)",glyph),new("EXIT",label)]),
            new("01:24.640",new(.40,.1,.52,.2))]);
        var area = ReadingArea.Controls() with {Enabled=true, Source=new(.70,.90,.30,.80), SpatialStyle=cover?"cover":"adjacent"};
        var engine = new Engine();
        using var session = new ReadingAreaSession([area],()=>new Reader(reading),engine,()=>100);
        session.SetTiming(new(SettleMs:0));
        var shown = new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Caption+=c=>{if(!c.Clear)shown.TrySetResult(c);};
        await session.ProcessAsync(Flat());
        var caption = await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var cell = Assert.Single(caption.Panel!.Cells);
        var source = new TextBox(.30,.70,.80,.90);
        Assert.Equal(new CropRegion(0,1,0,1),caption.Output);
        Assert.Equal("map",caption.Panel.Kind);
        Assert.Equal(backdrop,caption.Appearance!.Backdrop);
        Assert.Equal("EXIT",cell.Source);
        Assert.Equal("خروج",cell.Text);
        Assert.Equal(.0226,cell.LineHeight,8);
        Assert.True(cell.Box.Left>glyph.PlacedIn(source).Right);
        if(cover)Assert.True(cell.Box.Left<label.PlacedIn(source).Left && cell.Box.Right>label.PlacedIn(source).Right);
        else Assert.True(cell.Box.Left>label.PlacedIn(source).Right);
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public void AdjacentMenuLabelsUseFreeSpaceOnEitherSideAndDoNotPaintBackground()
    {
        var frame=Flat();
        var left=new TextLine("Settings",new(.10,.30,.24,.36));
        var right=new TextLine("Audio",new(.83,.45,.95,.51));
        var screen=new TextBox(0,0,1,1);
        var text=new Reading([left,right]);
        var panel=SpatialLabelLayout.Build(frame,text,text,screen,frame.Width,frame.Height,cover:false);
        Assert.Equal(2,panel.Cells.Count);
        Assert.True(panel.Cells[0].Box.Left>left.Box!.Value.Right);
        Assert.True(panel.Cells[1].Box.Right<right.Box!.Value.Left);
        Assert.Null(panel.Image);
    }

    [Fact]
    public async Task AShortDarkNotificationOwnsItsTextBeforeTheObjectiveCanReadIt()
    {
        var bounds=new CropRegion(.55,.95,.55,.95);
        var frame=Flat();
        PaintInk(frame,new(.62,.60,.77,.65));
        PaintInk(frame,new(.62,.72,.84,.77));
        var reading=new Reading([
            new("Lucia",new(.17,.11,.58,.25)),
            new("Meet me!",new(.17,.39,.75,.56))]);
        var notification=ReadingArea.Notification() with {Source=bounds,IntervalMs=16};
        var objective=ReadingArea.Instructions() with {Source=bounds,IntervalMs=16};
        var engine=new Engine();
        var captions=new ConcurrentQueue<AreaCaption>();
        long clock=100;
        using var session=new ReadingAreaSession([notification,objective],()=>new Reader(reading),engine,()=>clock);
        session.SetTiming(new(SettleMs:0));
        session.Caption+=captions.Enqueue;
        await session.ProcessAsync(frame);
        for(int i=0;i<100&&!captions.Any(c=>c.Id==notification.Id&&!c.Clear);i++)await Task.Delay(10);
        Assert.Contains(captions,c=>c.Id==notification.Id&&!c.Clear&&c.Text.Contains("تعال للقائي"));
        clock+=20;
        await session.ProcessAsync(frame);
        Assert.DoesNotContain(captions,c=>c.Id==objective.Id&&!c.Clear);
        Assert.Equal("Meet me!",Assert.Single(engine.Requests));
    }

    [Fact]
    public async Task AMapDescriptionIsNotTranslatedAgainAsAnObjective()
    {
        var region=new CropRegion(.25,.65,.25,.65);
        var map=ReadingArea.MapCard() with {Source=region,MapStyle="overlay",IntervalMs=16};
        var objective=ReadingArea.Instructions() with {Source=region,IntervalMs=16};
        var reading=new Reading([
            new("ROCKRIDGE LAB",new(.06,.14,.72,.24)),
            new("Find and destroy the Kitty Litter lab in Rockridge.",new(.06,.51,.85,.67))]);
        var engine=new Engine();
        long clock=100;
        using var session=new ReadingAreaSession([map,objective],()=>new Reader(reading),engine,()=>clock,game:"GTA VI");
        session.SetTiming(new(SettleMs:0));
        var shown = new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Caption+=c=>{if(!c.Clear&&c.Id==map.Id&&c.Text.Contains("تعال"))shown.TrySetResult(c);};
        var traces=new ConcurrentQueue<AreaTrace>();
        session.Trace+=traces.Enqueue;
        var frame=Flat();
        await session.ProcessAsync(frame);
        await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        clock+=20;
        await session.ProcessAsync(frame);
        Assert.DoesNotContain(traces,t=>t.AreaId==objective.Id&&t.Stage=="translating");
        Assert.Single(engine.Requests);
    }

    private static Frame Flat()
    {
        var frame=Frame.Blank(960,540);
        Array.Fill(frame.Pixels,(byte)38);
        return frame;
    }

    private static void PaintInk(Frame frame,TextBox box)
    {
        for(int y=(int)(box.Top*frame.Height);y<(int)(box.Bottom*frame.Height);y++)
        for(int x=(int)(box.Left*frame.Width);x<(int)(box.Right*frame.Width);x++)
        {
            if(x%8>1||y%8>2)continue;
            int pixel=y*frame.Stride+x*4;
            frame.Pixels[pixel]=frame.Pixels[pixel+1]=frame.Pixels[pixel+2]=240;
        }
    }

    private sealed class Reader(Reading reading):ITextReader
    {
        public string Read(Frame frame)=>reading.Text;
        public Reading ReadSpatial(Frame frame)=>reading;
        public Reading ReadLines(Frame frame,bool deep)=>reading;
    }

    private sealed class Engine:ITextTranslator
    {
        public ConcurrentQueue<string> Requests {get;}=new();
        public Task<string> TranslateAsync(string text,CancellationToken token=default)
        {
            Requests.Enqueue(text);
            return Task.FromResult("تعال للقائي.");
        }
    }
}
