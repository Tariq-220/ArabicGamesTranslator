// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class LayoutReplayTests_084
{
 [Fact]public void SavingsTerminologyAndTypographicBrandQuotesDoNotRejectAnArabicCard(){const string source="You are Buckin' Set. Keep adding to your Family Savings account.";const string output="أنت في Buckin’ Set. واصل إضافة الأموال إلى حساب Family Savings.";Assert.True(ArabicOutputQuality.Accepts(source,output));Assert.Contains("مدخرات العائلة",ArabicGameNames.Localize(source,output));Assert.False(ArabicOutputQuality.Accepts("Keep adding to your account.",output));}
 [Fact]public void AnObjectiveBelowSpeechDoesNotDisplaceTheGtaDialogue(){var input=new Reading([new("Jason",new(.25,.3,.4,.35)),new("We have to leave now.",new(.4,.3,.8,.35)),new("Pick up the package",new(.3,.8,.7,.86))]);var result=DialogueProfile.DialogueOnly(input,new(0,0,1,1),"GTA6");Assert.Contains("Jason:",result.Text);Assert.Contains("We have to leave now.",result.Text);Assert.DoesNotContain("Pick up",result.Text);}
 [Fact]public void WrappedSpeechIsKeptWhenAnObjectiveAppearsBelowIt(){var input=new Reading([new("Lucia: We need to",new(.3,.3,.7,.35)),new("get out of here.",new(.3,.36,.7,.41)),new("Deliver the package",new(.3,.8,.7,.86))]);var result=DialogueProfile.DialogueOnly(input,new(0,0,1,1),"Grand Theft Auto VI");Assert.Contains("get out of here",result.Text);Assert.DoesNotContain("Deliver the package",result.Text);}
}
