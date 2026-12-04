// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core.Tests;
public class PairingReadingTests_085{
 [Fact]public void TvCodeUsesTheSameHmacAsTheAndroidReceiver(){Assert.Equal("92f17e93c7fb937cfe0d41ae9eabe8583dd7af577ea91b521776dd47fa541792",TvCodePairing.Proof("12345678",string.Concat(Enumerable.Repeat("ab",16)),string.Concat(Enumerable.Repeat("cd",16)),"8787"));Assert.Equal("12345678",TvCodePairing.Normalize("١٢٣٤٥٦٧٨"));string nonce=new('a',32);Assert.True(TvCodePairing.Challenge("AGTV_CHALLENGE_V1 "+nonce+" "+new string('b',32),nonce,out _));Assert.False(TvCodePairing.Challenge("AGTV_CHALLENGE_V1 wrong "+new string('b',32),nonce,out _));}
 sealed class Reader(bool throws):ITextReader{public string Read(Frame f)=>throws?throw new InvalidOperationException("synthetic"):"";}
 sealed class Engine:ITextTranslator{public int Calls;public Task<string> TranslateAsync(string s,CancellationToken t=default){Calls++;return Task.FromResult("ترجمة.");}}
 sealed class Sender:ISubtitleSender{public void Clear(){}public void SendSubtitle(string s,int ms=15000,TextBox? b=null,bool paragraphs=false,bool replaces=false){}}
 [Theory][InlineData(true)][InlineData(false)]public async Task EmptyOrFailedOcrIsObservableWithoutSendingAProviderRequest(bool throws){var engine=new Engine();var pipeline=new SubtitlePipeline(new Reader(throws),engine,new Sender());OcrObservation? observed=null;pipeline.OcrObserved+=r=>observed=r;await pipeline.ProcessAsync(Frame.Blank(100,100),new(0,1,0,1));Assert.NotNull(observed);Assert.Equal("",observed.Text);Assert.Equal(throws,observed.Error is not null);Assert.Equal(0,engine.Calls);}
}
