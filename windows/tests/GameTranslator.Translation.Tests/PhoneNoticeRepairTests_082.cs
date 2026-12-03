// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Text.Json;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class PhoneNoticeRepairTests_082
{
 sealed class Provider:HttpMessageHandler{public int Calls;protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Calls++;using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));var texts=body.RootElement.GetProperty("text").EnumerateArray().Select(v=>v.GetString()!).ToArray();return new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{translations=texts.Select(s=>new{text=s.Contains("KG")?"علينا الانتظار حتى يصبح KG جاهزًا. ابقوا على أهبة الاستعداد وهواتفكم معكم.":"تعال والتق بي في PG من أجل تلك المهمة. نحتاج فقط إلى سائق إضافي."}).ToArray()}))};}}
 [Fact]public async Task LongPhoneAndIncomingNoticeAliasesPassTheRealProviderAndProfileValidationAndCache(){using var handler=new Provider();using var client=new HttpClient(handler);var deepl=new DeepLTranslator("fake:fx",null,client,game:"GTA6",rememberDialogue:false,validateArabic:true);ITextTranslator profile=new ProfileTranslator(deepl,"GTA6",joinLines:false);string[] source=["So we're on the same page. Just need to hold until KG is ready to go. We all on standby so I want your phones on, your bags packed, your heads in the game. Lucia it's up to you to tie up any loose ends you may have with these guys. Our only priority is getting this done.","Yo, meet here in PG for that thing. Easy money, just need an extra driver."];var first=await profile.TranslateManyAsync(source);Assert.Equal(2,first.Count);Assert.Contains("كي جي",first[0]);Assert.Contains("بي جي",first[1]);Assert.All(first,s=>Assert.False(string.IsNullOrWhiteSpace(s)));var cached=await profile.TranslateManyAsync(source);Assert.Equal(first,cached);Assert.Equal(1,handler.Calls);}
}
