using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class DialogueRecoveryTests_069
{
    [Theory]
    [InlineData("JJ Lucia", "Lucia")][InlineData("Li Lucia", "Lucia")]
    [InlineData("Di Jason", "Jason")][InlineData("ea Jason", "Jason")]
    [InlineData("L Passenger", "Passenger")][InlineData("i Eddie", "Eddie")]
    public void RecordedPrefixIsMetadataNotPartOfTheUtterance(string damaged,string expected)
        =>Assert.Equal(expected+": Do not bring 3 cars?",ArabicGameNames.NormalizeSpeakerLabels(damaged+": Do not bring 3 cars?"));

    [Theory][InlineData("Dr Jason")][InlineData("Mr Jason")][InlineData("Jill Lucia")][InlineData("Luis")]
    public void NormalNamePrefixesAndUnknownPeopleAreNotReassigned(string label)
        =>Assert.Equal(label+": Stay here.",ArabicGameNames.NormalizeSpeakerLabels(label+": Stay here."));

    [Fact]public async Task RecordedPrefixAlternationKeepsOneRequestAndOneCaption()
    {
        long at=0;var engine=new Engine();var sender=new FakeSender();
        var p=new SubtitlePipeline(new FakeReader("Jason: Real estate's the best investment.","Di Jason: Real estate's the best investment.","Jason: Real estate's the best investment."),engine,sender,clock:()=>at){SourceFilter=ArabicGameNames.NormalizeSpeakerLabels,GuardDamagedRereads=true,KeepRapidReplies=true};
        foreach(var t in new[]{0,500,600}){at=t;await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();}
        Assert.Equal(1,engine.Calls);Assert.Single(sender.Sent);
    }
    [Fact]public async Task FailureLogCarriesSafeSubtypeAndSameVisibleSentenceCanRecover()
    {
        long at=0;var engine=new Engine{FailFirst=true};var sender=new FakeSender();var discarded=new List<string>();
        var p=new SubtitlePipeline(new FakeReader("Jason: Stay here.","Jason: Stay here."),engine,sender,clock:()=>at);
        p.LineDiscarded+=(_,reason)=>discarded.Add(reason);
        await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();at=1500;
        await p.ProcessAsync(Frame.Blank(32,32),new());await p.WaitForTranslationsAsync();
        Assert.Contains("translation_failed_ServiceUnreachable;detail=deepl_timeout",discarded);
        Assert.Single(sender.Sent);Assert.Equal(2,engine.Calls);
    }
    sealed class Engine:ITextTranslator
    {
        public int Calls;public bool FailFirst;
        public Task<string> TranslateAsync(string source,CancellationToken token=default)
        {Calls++;return FailFirst&&Calls==1?Task.FromException<string>(new TranslatorException(TranslatorStatus.ServiceUnreachable,detailCode:"deepl_timeout")):Task.FromResult("جيسون: ابق هنا.");}
    }
}
