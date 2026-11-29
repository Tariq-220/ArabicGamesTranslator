using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class ReadingStabilityTests_068
{
    [Theory][InlineData("Jason: OkaL Shit")] [InlineData("Jason: Okaym Shi€")][InlineData("Jason: OkaL Shit;::")]
    public void RecordedFadingUtteranceHasOneSourceKey(string source)=>Assert.Equal("Jason: Okay. Shit.",DialogueProfile.English(source,"Grand Theft Auto VI"));
    [Fact]public void SourceRepairPreservesQuestionsAndLongerSentences()
    {
        Assert.Equal("Jason: Okay. Shit?",DialogueProfile.English("Jason: Okay. Shit?","Grand Theft Auto VI"));
        Assert.Equal("Jason: Okay, this is not what I wanted.",DialogueProfile.English("Jason: Okay, this is not what I wanted.","Grand Theft Auto VI"));
    }
    [Fact]public void GreetingElongationDoesNotCreateANewDialogueRequestKey()
        =>Assert.Equal("Yago: Hey you see me back there??",DialogueProfile.English("Yago: yoooooo you see me back there??","Grand Theft Auto VI"));
}
