// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core.Tests;

public class Windows47LiveReplayTests
{
    private sealed class Reader:ITextReader
    {
        public Reading Current=Reading.Empty;
        public Reading? Recovery;
        public int Recoveries;
        public string Read(Frame f)=>ReadLines(f,false).Text;
        public Reading ReadLines(Frame f,bool deep)
        {
            if(Recovery is not null&&f.Width>600){Recoveries++;return Recovery;}
            return Current;
        }
        public Reading ReadSpatial(Frame f)=>ReadLines(f,false);
    }
    private sealed class Engine:ITextTranslator
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Calls=new();
        public Task<string> TranslateAsync(string source,CancellationToken token=default)
        {
            Calls.Enqueue(source);
            if(source.StartsWith("-")||source.StartsWith("•"))throw new TranslatorException(TranslatorStatus.OutputRejected);
            return Task.FromResult("ترجمة عربية صالحة: "+(Calls.Count));
        }
    }
    private sealed class Sender:ISubtitleSender
    {
        public List<string> Captions=[];
        public void SendSubtitle(string text,int durationMs=15000,TextBox? box=null,bool paragraphs=false,bool replaces=false)=>Captions.Add(text);
        public void Clear(){}
    }
    private static Reading Mixed(string noise,string body)=>new([
        new(noise,new(.30,.78,.68,.82),LineHeight:.04),
        new(body,new(.19,.83,.81,.90),LineHeight:.07)]);
    [Fact]
    public async Task RecordedContaminatedDialogueDoesNotLoseFourValidBodies()
    {
        var reader=new Reader();var engine=new Engine();var sender=new Sender();long at=100;
        var pipeline=new SubtitlePipeline(reader,engine,sender,clock:()=>at){GuardDamagedRereads=true};
        // The actual reported OCR patterns, with synthetic spatial boxes based
        // on the visible ticker above the subtitle. No real frame is implied.
        var pairs=new[]{("- tn cal","to the many millions of fans"),("- curtE","It terrifies me to think about it."),
            ("• tn","Contact your local representatives. Today."),("- \"Ut","and, of course, there would have been a key.")};
        foreach(var (noise,body) in pairs)
        {
            reader.Current=Mixed(noise,body);
            for(int i=0;i<4;i++){await pipeline.ProcessAsync(Frame.Blank(800,600),new(.62,.97,.14,.86));at+=80;await pipeline.WaitForTranslationsAsync();}
            at+=350;
        }
        Assert.Equal(4,pairs.Count(p=>engine.Calls.Contains(p.Item2)));
        Assert.DoesNotContain(engine.Calls,x=>x.StartsWith("-")||x.StartsWith("•"));
        Assert.Equal(4,sender.Captions.Count);
    }
    [Fact]
    public async Task GarbageOrEmptyMainOcrGetsBoundedFocusedRecoveryWithoutChangingRoi()
    {
        var reader=new Reader{Current=new([new("• t7Trts nrx •rove-I",new(.2,.55,.8,.62))]),Recovery=new([new("Deep-sea pillaging must end.",new(.2,.78,.8,.88))])};
        var engine=new Engine();var sender=new Sender();long at=100;
        var p=new SubtitlePipeline(reader,engine,sender,clock:()=>at){GuardDamagedRereads=true};
        for(int i=0;i<3;i++){await p.ProcessAsync(Frame.Blank(800,600),new(.62,.97,.14,.86));at+=70;await p.WaitForTranslationsAsync();}
        Assert.Contains("Deep-sea pillaging must end.",engine.Calls);
        Assert.Equal(1,reader.Recoveries);
    }
    [Fact]
    public async Task SpeakerAndNormalWrappedLinesAreNotPruned()
    {
        var reader=new Reader{Current=new([new("Jason: We have to leave",new(.2,.70,.8,.77)),new("before they get here.",new(.25,.78,.75,.85))])};
        var engine=new Engine();var p=new SubtitlePipeline(reader,engine,new Sender()){GuardDamagedRereads=true};
        for(int i=0;i<3;i++)await p.ProcessAsync(Frame.Blank(800,600),new(.62,.97,.14,.86));
        await p.WaitForTranslationsAsync();
        Assert.Contains("Jason: We have to leave\nbefore they get here.",engine.Calls);
    }
    private static Frame BubblePage(bool gap)
    {
        var f=Frame.Blank(400,400);
        for(int y=110;y<205;y++)for(int x=40;x<360;x++)for(int c=0;c<3;c++)f.Pixels[y*f.Stride+x*4+c]=(byte)(gap&&y>=155&&y<165?20:230);
        return f;
    }
    [Fact]
    public void SameColourBubblesWithVisibleGapAreNotMergedButContinuousWrapIs()
    {
        var rows=new Reading([new("Meet me at the station.",new(.15,.30,.85,.385)),new("I am on my way.",new(.15,.415,.85,.50))]);
        Assert.Equal(2,SpatialText.Build(BubblePage(true),rows,ReadingAreaKind.Phone,false).Cells.Count);
        Assert.Equal(1,SpatialText.Build(BubblePage(false),rows,ReadingAreaKind.Phone,false).Cells.Count);
    }
    [Fact]
    public void MapInviteControlIsRemovedWithoutRemovingRealDescription()
    {
        var input=Reading.FromText("MEET WITH ABE\nHead to the office to finalize the details.\nINVITEJASON O");
        var clean=AuxiliaryReadingEvidence.Select(input,ReadingAreaKind.MapCard);
        Assert.Equal("MEET WITH ABE\nHead to the office to finalize the details.",clean.Text);
        Assert.Equal("Lucia only",MapTextPieces.CleanRow("LLucia only"));
    }
    [Fact]
    public async Task VerifiedMapStartsWithoutWaitingForAnotherRoundRobinVisit()
    {
        long at=100;var reader=new Reader{Current=new([new("STEAL VEHICLES FOR MOSES",new(.08,.08,.8,.15)),new("Moses is after a few specific vehicles and will pay extra for them.",new(.08,.20,.90,.32))])};
        var engine=new Engine();var card=ReadingArea.MapCard() with{Source=new(.371,.73,.535,.864),IntervalMs=450,MapStyle="classic"};
        using var session=new ReadingAreaSession([card],()=>reader,engine,()=>at,game:"GTA6");
        session.SetTiming(new(SettleMs:120));
        var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)35);
        await session.ProcessAsync(frame);
        for(int i=0;i<100&&!engine.Calls.Any();i++)await Task.Delay(5);
        Assert.Contains("Moses is after a few specific vehicles and will pay extra for them.",engine.Calls);
    }
    [Fact]
    public async Task VerifiedMapSwitchStartsAfterOldProviderReleasesWithoutWaitingForAnotherFrame()
    {
        long at=100;var reader=new Reader{Current=new([new("RANDY'S WISH LIST",new(.08,.08,.8,.15)),new("Randy Kozlov provided a list of high-end cars he wants.",new(.08,.20,.90,.32))])};
        var engine=new BlockedMapEngine();var card=ReadingArea.MapCard() with{Source=new(.371,.73,.535,.864),IntervalMs=450,MapStyle="classic"};
        using var session=new ReadingAreaSession([card],()=>reader,engine,()=>at,game:"GTA6");
        session.SetTiming(new(SettleMs:0));
        var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)35);
        await session.ProcessAsync(frame);
        await engine.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        at+=500;
        reader.Current=new([new("STEAL VEHICLES FOR MOSES",new(.08,.08,.8,.15)),new("Moses is after a few specific vehicles and will pay extra for them.",new(.08,.20,.90,.32))]);
        // New pixels ensure that identical-frame reuse is not triggered.
        var next=Frame.Blank(800,600);Array.Fill(next.Pixels,(byte)36);
        await session.ProcessAsync(next);
        engine.Release.TrySetResult();
        for(int i=0;i<100&&!engine.Calls.Any(x=>x.Contains("Moses",StringComparison.OrdinalIgnoreCase));i++)await Task.Delay(5);
        Assert.True(engine.Calls.Any(x=>x.Contains("Moses",StringComparison.OrdinalIgnoreCase)));
    }
    private sealed class BlockedMapEngine:ITextTranslator
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Calls=new();
        public readonly TaskCompletionSource Started=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string> TranslateAsync(string source,CancellationToken token=default)
        {
            Calls.Enqueue(source);if(source.Contains("Randy",StringComparison.OrdinalIgnoreCase)){Started.TrySetResult();await Release.Task;}
            return "وصف عربي.";
        }
    }
    [Fact]
    public async Task VerifiedPhonePageCanRecoverFromIncompleteReadAtHigherResolution()
    {
        long at=100;
        var reader=new PhoneReader();
        var card=ReadingArea.Phone() with{AutoDetect=false,Source=new(.1,.9,.5,.95),IntervalMs=450};
        using var session=new ReadingAreaSession([card],()=>reader,new Engine(),()=>at);
        var chosen=new System.Collections.Concurrent.ConcurrentQueue<AreaCaption>();session.Caption+=chosen.Enqueue;
        session.SetTiming(new(SettleMs:0));
        var frame=Frame.Blank(800,600);Array.Fill(frame.Pixels,(byte)230);
        for(int y=273;y<303;y++)for(int x=433;x<548;x++)for(int c=0;c<3;c++)frame.Pixels[y*frame.Stride+x*4+c]=25;
        for(int y=393;y<428;y++)for(int x=577;x<728;x++)for(int c=0;c<3;c++)frame.Pixels[y*frame.Stride+x*4+c]=25;
        await session.ProcessAsync(frame);
        for(int i=0;i<100&&!chosen.Any(x=>!x.Clear);i++)await Task.Delay(5);
        Assert.Equal(1,reader.Recoveries);
        Assert.True(chosen.Any(x=>!x.Clear));
    }
    private sealed class PhoneReader:ITextReader
    {
        public int Recoveries;
        public string Read(Frame frame)=>ReadSpatial(frame).Text;
        public Reading ReadSpatial(Frame frame)
        {
            if(frame.Width>500){Recoveries++;return new([new("Jason",new(.20,.04,.60,.10)),new("We should swing by first.",new(.12,.22,.82,.28)),new("Let me take a look.",new(.20,.43,.87,.49)),new("I am ready to go.",new(.08,.65,.70,.70))]);}
            // Two map-like blocks without a real sender or a verified panel.
            return new([new("some other stuff",new(.10,.45,.40,.50)),new("maybe we should go there",new(.50,.70,.90,.76))]);
        }
    }
    [Fact]
    public void VerifiedShortNoticeReplyIsNotRejectedAsSenderOnly()
    {
        var f=Frame.Blank(400,200);Array.Fill(f.Pixels,(byte)230);
        Assert.True(NotificationReadingEvidence.Accepts(f,new([new("Lucia",new(.15,.07,.70,.18)),new("OK",new(.15,.36,.55,.52))]),boundedCard:true));
        Assert.False(NotificationReadingEvidence.Accepts(f,new([new("Lucia",new(.15,.07,.70,.18))]),boundedCard:true));
    }
}
