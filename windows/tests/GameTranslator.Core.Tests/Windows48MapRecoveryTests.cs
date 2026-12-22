// SPDX-License-Identifier: AGPL-3.0-only
using System.Collections.Concurrent;

namespace GameTranslator.Core.Tests;

public class Windows48MapRecoveryTests
{
    private const string Title="STEAL VEHICLES FOR MOSES";
    private const string Body="Moses is after a few specific vehicles and will pay extra for them.";
    private static Reading Mission(string title,string body)=>new([
        new(title,new(.08,.08,.80,.15)),new(body,new(.08,.20,.90,.32))]);
    private sealed class Reader:ITextReader
    {
        public Reading Current=Reading.Empty;
        public string Read(Frame f)=>Current.Text;
        public Reading ReadSpatial(Frame f)=>Current;
        public Reading ReadMap(Frame f)=>Current;
    }
    private sealed class Engine(bool rejectTitleOnce=false):ITextTranslator
    {
        public int TitleCalls;
        public Task<string> TranslateAsync(string source,CancellationToken token=default)
        {
            if(source==Title){
                if(Interlocked.Increment(ref TitleCalls)==1&&rejectTitleOnce)
                    return Task.FromResult("");
                return Task.FromResult("اسرق المركبات لموسى");
            }
            return Task.FromResult("وصف عربي للمهمة الحالية.");
        }
    }
    private static Frame Scene(bool changed=false)
    {
        var f=Frame.Blank(800,600);
        for(int i=0;i<f.Pixels.Length;i+=4){f.Pixels[i]=f.Pixels[i+1]=f.Pixels[i+2]=30;f.Pixels[i+3]=255;}
        // Nonuniform navigation strip and background variation outside OCR rows.
        for(int y=15;y<45;y++)for(int x=20;x<90;x++)
            for(int c=0;c<3;c++)f.Pixels[y*f.Stride+x*4+c]=(byte)(changed?180:220);
        if(changed)f.Pixels[410*f.Stride+470*4]=50;
        return f;
    }
    private static ReadingArea Area()=>ReadingArea.MapCard() with{
        Enabled=true,MapStyle="overlay",Source=new(.35,.80,.50,.90),IntervalMs=16,DurationMs=1000};
    private static async Task Wait(Func<bool> condition)
    {
        for(int i=0;i<120&&!condition();i++)await Task.Delay(5);
        Assert.True(condition());
    }
    [Fact] public async Task PartialMapRetriesRejectedHeadingInsteadOfRenewingTheBodyForever()
    {
        long at=100;var reader=new Reader{Current=Mission(Title,Body)};var engine=new Engine(rejectTitleOnce:true);
        using var session=new ReadingAreaSession([Area()],()=>reader,engine,()=>at,game:"GTA6");
        session.SetTiming(new(SettleMs:0));var events=new ConcurrentQueue<AreaCaption>();session.Caption+=events.Enqueue;
        await session.ProcessAsync(Scene());
        await Wait(()=>events.Any(c=>!c.Clear&&c.Text.Contains("وصف")&&!c.Text.Contains("اسرق")));
        for(int i=0;i<8&&!events.Any(c=>c.Text.Contains("اسرق"));i++){
            at+=1100;await session.ProcessAsync(Scene());await Task.Delay(30);
        }
        Assert.True(engine.TitleCalls>=2);
        Assert.Contains(events,c=>!c.Clear&&c.Text.Contains("اسرق")&&c.Text.Contains("وصف"));
    }
    [Fact] public async Task EstablishedMapSurvivesTemporaryNavigationOcrMissButNotChangedContent()
    {
        long at=100;var reader=new Reader{Current=Mission("INSPECT THE SHIPPING RECORDS","Read the records and find the location of the missing shipment.")};
        var navigation=new Reader{Current=new([new("MAP",new(.1,.05,.2,.12)),new("BRIEF",new(.3,.05,.4,.12))])};
        using var session=new ReadingAreaSession([Area()],()=>navigation,new Engine(),()=>at,game:"GTA6",selectReader:_=>reader);
        session.SetTiming(new(SettleMs:0));var events=new ConcurrentQueue<AreaCaption>();session.Caption+=events.Enqueue;
        await session.ProcessAsync(Scene());
        await Wait(()=>events.Any(c=>!c.Clear));
        navigation.Current=Reading.Empty;at=680;await session.ProcessAsync(Scene(changed:true));await Task.Delay(50);
        Assert.DoesNotContain(events,c=>c.Clear);
        reader.Current=Mission("GOOD MORNING FRIEND","Can you come pick me up from the cafe today?");
        at=940;await session.ProcessAsync(Scene());await Task.Delay(30);
        Assert.Contains(events,c=>c.Clear);
    }
}
