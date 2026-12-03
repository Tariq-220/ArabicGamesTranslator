// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Text.Json;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class PhoneMapReliabilityTests_083
{
 const string Source="So we're on the same page. We got everything set on our end. Just need to hold until KG is ready to go. We all on standby so I want your phones on, your bags packed, your heads in the game. Our only priority is getting this done.";
 sealed class Provider:HttpMessageHandler
 {
  public readonly List<string[]> Requests=[];
  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){using var json=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));var texts=json.RootElement.GetProperty("text").EnumerateArray().Select(v=>v.GetString()!).ToArray();Requests.Add(texts);return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{translations=texts.Select(t=>new{text=t==Source?"علينا الانتظار حتى ينتهي العمل finish ثم نعود إلى المنزل.":"علينا الانتظار حتى تنتهي الاستعدادات ثم نبدأ العمل مع الجميع."}).ToArray()}))};}
 }
 [Fact]public async Task RejectedWholeMessageCanRecoverThroughRealSentenceTransportWithoutRelaxingArabicValidation(){using var handler=new Provider();using var client=new HttpClient(handler);var provider=new DeepLTranslator("fake:fx",null,client,game:"GTA6",rememberDialogue:false,validateArabic:true);var profile=new ProfileTranslator(provider,"GTA6",joinLines:false);var first=await profile.TranslateManyAsync([Source]);Assert.Equal("",Assert.Single(first));Assert.Contains("finish",profile.RejectedOutput(Source));var recovered=await profile.TranslateAsync(Source);Assert.True(ArabicOutputQuality.Accepts(Source,recovered));Assert.DoesNotContain("finish",recovered);Assert.Equal(2,handler.Requests.Count);Assert.Equal(Source,Assert.Single(handler.Requests[0]));Assert.True(handler.Requests[1].Length>1);Assert.All(handler.Requests[1],t=>Assert.NotEqual(Source,t));Assert.Equal(recovered,await profile.TranslateAsync(Source));Assert.Equal(2,handler.Requests.Count);}
}
