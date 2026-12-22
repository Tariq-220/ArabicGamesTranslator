// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core.Tests;
public sealed class SavedAreaBeforeQueueTests
{
    const string Body="Fashion retailer selling vibrant clubwear, footwear, and accessories.";
    sealed class Reader:ITextReader
    {
        Reading Result => new([new("NOLA - OCEAN BEACH",new(.05,.05,.9,.13)),new(Body,new(.05,.23,.9,.46))]);
        public string Read(Frame f)=>Result.Text;
        public Reading ReadSpatial(Frame f)=>Result;
        public Reading ReadMap(Frame f)=>Result;
    }
    sealed class Engine:ITextTranslator
    {
        public int Calls;
        public Task<string> TranslateAsync(string text,CancellationToken token=default)
        {Interlocked.Increment(ref Calls);return Task.FromResult("ترجمة المحرك");}
    }
    static Frame Flat(){var frame=Frame.Blank(600,400);for(int n=0;n<frame.Pixels.Length;n+=4){frame.Pixels[n]=frame.Pixels[n+1]=frame.Pixels[n+2]=35;frame.Pixels[n+3]=255;}return frame;}

    [Fact]
    public async Task AcceptedMapUsesSavedPlainBodyBeforeProviderQueue()
    {
        var area=ReadingArea.MapCard() with{MapStyle="overlay",Structured=false,Source=new(0,1,0,1),IntervalMs=16};
        var engine=new Engine();
        var shown=new TaskCompletionSource<AreaCaption>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var session=new ReadingAreaSession([area],()=>new Reader(),engine,()=>100,
            game:"GTA6",savedLookup:text=>text==Body?"متجر الملابس والأحذية والإكسسوارات.":null);
        session.SetTiming(new(SettleMs:0));
        session.Caption+=c=>{if(!c.Clear&&c.Text.Contains("متجر الملابس"))shown.TrySetResult(c);};
        await session.ProcessAsync(Flat());
        var caption=await shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Contains("نولا",caption.Text);
        Assert.Equal(0,engine.Calls);
    }
    [Fact]
    public async Task ReviewedOnlyMapDoesNotReadOrdinarySavedMemory()
    {
        var area=ReadingArea.MapCard() with{MapStyle="overlay",Structured=false,Source=new(0,1,0,1),IntervalMs=16,
            Appearance=new CaptionAppearance(ReviewedOnly:true)};
        var engine=new Engine();
        int savedCalls=0;
        var reached=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var session=new ReadingAreaSession([area],()=>new Reader(),engine,()=>100,game:"GTA6",
            savedLookup:text=>{Interlocked.Increment(ref savedCalls);return "ترجمة محفوظة";});
        session.SetTiming(new(SettleMs:0));
        session.Trace+=t=>{if(t.Stage=="rejected_output"&&t.Source.Contains(Body))reached.TrySetResult();};
        await session.ProcessAsync(Flat());
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0,savedCalls);
        Assert.Equal(0,engine.Calls);
    }
}
