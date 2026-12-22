// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;

namespace GameTranslator.Core.Tests;

public class ShiftLeftWindows45Tests
{
    private static Reading Mission(string title, string body)=>new([
        new(title,new(.08,.08,.80,.15)),
        new(body,new(.08,.20,.90,.32))]);

    private static Frame Flat(byte n=35)
    {
        var f=Frame.Blank(800,600);
        for(int i=0;i<f.Pixels.Length;i+=4){f.Pixels[i]=f.Pixels[i+1]=f.Pixels[i+2]=n;f.Pixels[i+3]=255;}
        return f;
    }

    private sealed class Reader(Reading initial):ITextReader
    {
        public Reading Value=initial;
        public int Calls;
        public string Read(Frame frame)=>Value.Text;
        public Reading ReadSpatial(Frame frame){Calls++;return Value;}
        public Reading ReadMap(Frame frame)=>ReadSpatial(frame);
        public Reading ReadInterface(Frame frame,ReadingAreaKind kind)=>ReadSpatial(frame);
    }

    private sealed class Engine:ITextTranslator
    {
        public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult(source.Contains("Moses",StringComparison.OrdinalIgnoreCase)?"أحضر السيارات لموسى.":"ترجمة عربية للنص الحالي.");
    }

    private static async Task Wait(Func<bool> condition)
    {
        for(int i=0;i<100&&!condition();i++)await Task.Delay(5);
        Assert.True(condition());
    }

    [Fact] public void MosesHasTheSameBoundedMapEvidenceAsRandy()
    {
        Assert.True(MapSceneEvidence.CardPresent(Flat(),Mission("STEAL VEHICLES FOR MOSES","Moses is after a few specific vehicles and will pay extra for them.")));
        Assert.False(MapSceneEvidence.CardPresent(Flat(),Mission("MONDAY LUNCH MENU","Moses is after a few specific vehicles and will pay extra for them.")));
        Assert.False(MapSceneEvidence.CardPresent(Flat(240),Mission("STEAL VEHICLES FOR MOSES","Moses is after a few specific vehicles and will pay extra for them.")));
    }

    [Fact] public void LeftRobberiesSidebarProvesTheMapEvenWithoutTopTabs()
    {
        var visible=new Reading([
            new("ROB BERIES",new(.03,.08,.21,.11)),
            new("Speak to Yasmani for Work",new(.04,.15,.30,.18)),
            new("Randy's Wish List",new(.04,.25,.24,.28)),
            new("TARGETS",new(.04,.39,.13,.42)),
            new("Bank Jobs",new(.04,.47,.21,.50))]);
        Assert.True(MapSceneEvidence.Present(visible));
        Assert.False(MapSceneEvidence.Present(new(visible.Lines.Where(l=>!l.Text.Contains("BERIES")))));
        Assert.False(MapSceneEvidence.Present(new(visible.Lines.Select(l=>l with {Box=l.Box!.Value with {Left=.60,Right=.90}}))));
    }

    [Fact] public async Task ProvenMapClearsThePreviousPauseMenuBeforeItsNextScan()
    {
        long at=100;
        var menu=ReadingArea.Menu() with {IntervalMs=1000};
        var map=ReadingArea.MapCard() with {Enabled=true,Source=new(.371,.73,.535,.864),IntervalMs=16,MapStyle="classic"};
        var menuReader=new Reader(new([
            new("Settings",new(.15,.04,.24,.09)),
            new("Game",new(.17,.22,.25,.26))]));
        var mapReader=new Reader(Mission("RANDY'S WISH LIST","Randy Kozlov provided a list of high-end cars he wants."));
        var events=new ConcurrentQueue<AreaCaption>();
        using var session=new ReadingAreaSession([menu,map],()=>new Reader(Reading.Empty),new Engine(),()=>at,game:"GTA6",
            selectReader:a=>a.Kind==ReadingAreaKind.Menu?menuReader:mapReader);
        session.SetTiming(new(SettleMs:0));
        session.Caption+=events.Enqueue;
        await session.ProcessAsync(Flat());
        await Wait(()=>events.Any(c=>c.Id==menu.Id&&!c.Clear));
        at=180;await session.ProcessAsync(Flat());
        Assert.Contains(events,c=>c.Id==menu.Id&&c.Clear);
        Assert.Equal(1,menuReader.Calls);
        await Wait(()=>events.Any(c=>c.Id==map.Id&&!c.Clear));
    }

    [Fact] public async Task NearlyIdenticalPhoneCropCannotOwnTheMapAsTheSelectionChanges()
    {
        long at=100;
        var source=new CropRegion(.371,.73,.535,.864);
        var map=ReadingArea.MapCard() with {Enabled=true,Source=source,IntervalMs=16,MapStyle="classic"};
        var phone=ReadingArea.CarPhone() with {Enabled=true,Source=new(.18,.88,.534,.863),AutoDetect=false,IntervalMs=16};
        var reader=new Reader(Mission("RANDY'S WISH LIST","Randy Kozlov provided a list of high-end cars he wants."));
        var events=new ConcurrentQueue<AreaCaption>();
        using var session=new ReadingAreaSession([phone,map],()=>new Reader(Reading.Empty),new Engine(),()=>at,game:"GTA6",selectReader:_=>reader);
        session.SetTiming(new(SettleMs:0));session.Caption+=events.Enqueue;
        await session.ProcessAsync(Flat());
        at=180;await session.ProcessAsync(Flat());
        await Wait(()=>events.Any(c=>c.Id==map.Id&&!c.Clear));
        reader.Value=Mission("STEAL VEHICLES FOR MOSES","Moses is after a few specific vehicles and will pay extra for them.");
        bool HasMoses()=>events.Any(c=>c.Id==map.Id&&!c.Clear&&c.Text.Contains("لموسى",StringComparison.Ordinal));
        // An earlier partial emit can arrive just before its translation task releases the slot.
        for(int tick=0;tick<10&&!HasMoses();tick++){at+=90;await session.ProcessAsync(Flat());await Task.Delay(10);}
        Assert.True(HasMoses(),string.Join(" | ",events.Select(e=>e.Clear?"clear":e.Id+":"+e.Text+":"+string.Join(",",e.Panel?.Cells.Select(c=>c.Source)??[]))));
        Assert.Contains(events,c=>c.Id==map.Id&&c.Clear);
        Assert.DoesNotContain(events,c=>c.Id==phone.Id&&!c.Clear);
    }

    [Fact] public async Task VisibleMenuGetsOneEarlyRecheckButSurvivesASingleMiss()
    {
        long at=100;
        var menu=ReadingArea.Menu() with {IntervalMs=900};
        var original=new Reading([new TextLine("Settings",new(.12,.04,.28,.09))]);
        var reader=new Reader(original);
        var events=new ConcurrentQueue<AreaCaption>();
        using var session=new ReadingAreaSession([menu],()=>reader,new Engine(),()=>at,game:"GTA6");
        session.SetTiming(new(SettleMs:0));session.Caption+=events.Enqueue;
        await session.ProcessAsync(Flat());
        await Wait(()=>events.Any(c=>!c.Clear));
        reader.Value=Reading.Empty;at=1010;
        await session.ProcessAsync(Flat());
        Assert.DoesNotContain(events,c=>c.Clear);
        at=1270;await session.ProcessAsync(Flat());
        Assert.Contains(events,c=>c.Clear);
        Assert.Equal(3,reader.Calls);
    }

    [Fact] public async Task VerifiedLocalMapBlocksTipsEvenWithAnUnreadableTopStrip()
    {
        long at=100;
        var map=ReadingArea.MapCard() with {Enabled=true,Source=new(.371,.73,.535,.864),IntervalMs=16};
        var tip=ReadingArea.Tip() with {Enabled=true,IntervalMs=16};
        var seen=new ConcurrentQueue<(string Id,string Status)>();
        using var session=new ReadingAreaSession([map,tip],()=>new Reader(Reading.Empty),new Engine(),()=>at,game:"GTA6",
            selectReader:a=>new Reader(a.Kind==ReadingAreaKind.MapCard?Mission("RANDY'S WISH LIST","Randy Kozlov provided a list of high-end cars he wants."):
            new Reading([new TextLine("Randy's Wish List",new(.12,.04,.28,.09))])));
        session.SetTiming(new(SettleMs:0));session.Status+=(id,status)=>seen.Enqueue((id,status));
        await session.ProcessAsync(Flat());at=180;await session.ProcessAsync(Flat());
        Assert.Contains(seen,item=>item.Id==tip.Id&&item.Status.Contains("متوقفة"));
        at=240;await session.ProcessAsync(Flat(240));at=320;await session.ProcessAsync(Flat(240));
        Assert.Equal(1,seen.Count(item=>item.Id==tip.Id&&item.Status.Contains("متوقفة")));
    }

    [Fact] public async Task VerifiedPhoneGetsOneEarlyConfirmationWithoutOpeningTheFilter()
    {
        long at=100;
        var phone=ReadingArea.Phone() with {Enabled=true,Source=new(.08,.93,.38,.72),AutoDetect=false,IntervalMs=900};
        var reader=new Reader(new([
            new("Lucia",new(.20,.03,.75,.10)),
            new("Can you meet me downtown tonight?",new(.13,.24,.89,.30)),
            new("I can be there after dinner.",new(.15,.43,.92,.49)),
            new("We can take my old car.",new(.18,.65,.85,.70))]));
        var events=new ConcurrentQueue<AreaCaption>();
        using var session=new ReadingAreaSession([phone],()=>new Reader(Reading.Empty),new Engine(),()=>at,game:"GTA6",selectReader:_=>reader);
        session.SetTiming(new(SettleMs:120));session.Caption+=events.Enqueue;
        await session.ProcessAsync(Flat(230));
        Assert.Empty(events);
        at=240;await session.ProcessAsync(Flat(230));
        await Wait(()=>events.Any(c=>!c.Clear));
        Assert.Equal(2,reader.Calls);
        at=400;await session.ProcessAsync(Flat(230));
        Assert.Equal(2,reader.Calls);
    }
}
