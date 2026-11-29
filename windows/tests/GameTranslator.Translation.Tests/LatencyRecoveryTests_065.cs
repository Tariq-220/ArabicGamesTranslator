using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class LatencyRecoveryTests_065
{
    [Theory]
    [InlineData("Mia: Baby, your mama is a genius.","Mia: أمك عبقرية.","ميا: أمك عبقرية.")]
    [InlineData("Mia wants to do something about the house she's selling.","Mia تريد أن تفعل شيئًا بشأن المنزل الذي تبيعه.","ميا تريد أن تفعل شيئًا بشأن المنزل الذي تبيعه.")]
    [InlineData("Noah from the Dodos Rising protest group wants to shut down the chimp sanctuary.","Noah من مجموعة Dodos Rising الاحتجاجية يريد إغلاق محمية الشمبانزي.","نوح من مجموعة دودوز رايزينغ الاحتجاجية يريد إغلاق محمية الشمبانزي.")]
    [InlineData("Terro: Agh!","Terro: آه!","تيرو: آه!")]
    public async Task NewRecordedSpeakersAndMapNamesDoNotLeaveLatinOrRejectAnArabicBody(string source,string provider,string expected)
    {
        var p=new ProfileTranslator(new Engine(provider),"GTA6",joinLines:false);Assert.Equal(expected,await p.TranslateAsync(source));
    }
    [Theory][InlineData("• Mia: Baby, your mama is a genius.")][InlineData("o. Mia: Baby, your mama is a genius.")]
    public void RecordedPrefixesAreNormalizedBeforeTheDialogueCache(string source)=>Assert.Equal("Mia: Baby, your mama is a genius.",DialogueProfile.English(source,"GTA6"));
    private sealed class Engine(string output):ITextTranslator{public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult(output);}
}
