using System.Net;
using System.Text.Json;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class MapNoticeRecoveryTests_080
{
 sealed class Service(Func<HttpResponseMessage> response):HttpMessageHandler{public int Calls;protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Calls++;return Task.FromResult(response());}}
 [Theory][InlineData(429,TranslatorStatus.ServiceBusy,OnlineKeyState.RateLimited)][InlineData(456,TranslatorStatus.QuotaExceeded,OnlineKeyState.QuotaExceeded)]public async Task DeepLLimitsHaveDifferentCausesAndKeepTheirRealStatus(int code,TranslatorStatus expected,OnlineKeyState state){var service=new Service(()=>new((HttpStatusCode)code));using var http=new HttpClient(service);var engine=new DeepLTranslator("fake:fx",null,http);var failure=await Assert.ThrowsAsync<TranslatorException>(()=>engine.TranslateAsync("Open the door."));Assert.Equal(expected,failure.Status);Assert.Equal(state,engine.LastError);Assert.Equal("deepl_http_"+code,failure.DetailCode);var usage=await DeepLTranslator.CheckAsync("fake:fx",http);Assert.Equal(state,usage.State);Assert.Equal("deepl_http_"+code,usage.DetailCode);}
 [Fact]public async Task NewAccountBelowItsLimitIsNotReportedAsQuotaExhausted(){var handler=new Service(()=>new(HttpStatusCode.OK){Content=new StringContent("{\"character_count\":0,\"character_limit\":500000}")});Assert.Equal(new OnlineKeyCheck(OnlineKeyState.Valid,0,500000),await DeepLTranslator.CheckAsync("fake:fx",new HttpClient(handler)));}
 sealed class Cached:ITextTranslator{public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult("<ag>متجر قروض به أوراق نقدية مميزة في الموقع.</ag>");}
 [Fact]public async Task MapLoanStoreWordingIsCorrectedWithoutAnotherProviderRequest(){var source=StyledAreaText.Encode([new("Loan store with marked bills on site.")]);var result=await new ProfileTranslator(new Cached(),"GTA6").TranslateAsync(source);Assert.Contains("محل رهونات",StyledAreaText.Plain(result));Assert.Contains("معلّمة",StyledAreaText.Plain(result));Assert.True(ArabicOutputQuality.Accepts(source,result));}
}
