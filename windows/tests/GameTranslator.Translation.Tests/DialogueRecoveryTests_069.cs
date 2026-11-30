using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;
public class DialogueRecoveryTests_069
{
    [Theory]
    [InlineData("JJ Lucia: Oh no, no crying. Tell mommy.","JJ لوسيا: لا تبكي. أخبر أمك.","لوسيا: لا تبكي. أخبر أمك.")]
    [InlineData("Di Jason: Real estate's the best investment.","Di جيسون: العقارات هي أفضل استثمار.","جيسون: العقارات هي أفضل استثمار.")]
    [InlineData("ea Jason: Our bad. Never mind.","ja جيسون: هذا خطأنا. لا يهم.","جيسون: هذا خطأنا. لا يهم.")]
    [InlineData("L Passenger: Tony, tell them to close now.","L الراكب: توني، أخبرهم بالإغلاق الآن.","الراكب: توني، أخبرهم بالإغلاق الآن.")]
    [InlineData("i Eddie: You scream financial fortitude.","i إدي: أنت تجسد القوة المالية.","إدي: أنت تجسد القوة المالية.")]
    [InlineData("Flamingo Man: What are you screaming for?","Flamingo الرجل: لماذا تصرخ؟","رجل الفلامنغو: لماذا تصرخ؟")]
    [InlineData("Automated Voice: Please hold.","Automated Voice: يرجى الانتظار.","الصوت الآلي: يرجى الانتظار.")]
    public async Task SourceGroundedAuthorRepairKeepsAnOtherwiseValidArabicSentence(string source,string output,string expected)
        =>Assert.Equal(expected,await new ProfileTranslator(new Output(output),"GTA6").TranslateAsync(source));

    [Fact]public async Task AuthorRepairDoesNotPermitUntranslatedDialogueOrUnknownAuthorsToBeRenamed()
    {
        await Assert.ThrowsAsync<TranslatorException>(()=>new ProfileTranslator(new Output("Di جيسون: the best investment."),"GTA6").TranslateAsync("Di Jason: The best investment."));
        Assert.Equal("الدكتور جيسون: ابق هنا.",await new ProfileTranslator(new Output("الدكتور جيسون: ابق هنا."),"GTA6").TranslateAsync("Dr Jason: Stay here."));
    }
    [Fact]public void ExactRecordedTrailingGlyphRepairPreservesNumbersNegationAndOtherWords()
    {
        Assert.Equal("Local: embrace full decentralization.",DialogueProfile.English("Local: embrace full decentralizationv.","GTA6"));
        Assert.Equal("Local: not controlled by the principal agents?",DialogueProfile.English("Local: not controlled by the principal agentsr?","GTA6"));
        Assert.Equal("Jason: Do not call agents 3 or Dr Jason.",DialogueProfile.English("Jason: Do not call agents 3 or Dr Jason.","GTA6"));
    }
    [Fact]public async Task FastTransientFailureRecoversTheSameSentenceWithoutLosingFollowingReplies()
    {
        var handler=new Server((call,_,_)=>Task.FromResult(call==1?new(HttpStatusCode.ServiceUnavailable):Arabic()));
        var engine=new DeepLTranslator("fake:fx",null,new HttpClient(handler),game:"GTA6",validateArabic:true);
        Assert.Equal("ابق هنا.",await engine.TranslateAsync("Stay here."));Assert.Null(engine.LastError);Assert.Equal(2,handler.Calls);
        Assert.Equal(handler.Sources[0],handler.Sources[1]);await engine.TranslateAsync("Do not leave.");Assert.Equal(3,handler.Calls);
    }
    [Fact]public async Task PersistentFailureStopsAfterOneRetryAndReportsHttpAndCooldownSeparately()
    {
        var handler=new Server((_,_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));
        var engine=new DeepLTranslator("fake",null,new HttpClient(handler));
        var first=await Assert.ThrowsAsync<TranslatorException>(()=>engine.TranslateAsync("Stay here."));
        Assert.Equal("deepl_http_502",first.DetailCode);Assert.Equal(2,handler.Calls);
        var next=await Assert.ThrowsAsync<TranslatorException>(()=>engine.TranslateAsync("Do not leave."));
        Assert.Equal("deepl_cooldown_after_deepl_http_502",next.DetailCode);Assert.Equal(2,handler.Calls);
    }
    [Theory][InlineData(403)][InlineData(429)][InlineData(456)]
    public async Task KeyAndQuotaFailuresAreNeverRetriedImmediately(int status)
    {
        var handler=new Server((_,_,_)=>Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)));
        var e=await Assert.ThrowsAsync<TranslatorException>(()=>new DeepLTranslator("fake",null,new HttpClient(handler)).TranslateAsync("Stay here."));
        Assert.Equal("deepl_http_"+status,e.DetailCode);Assert.Equal(1,handler.Calls);
    }
    [Fact]public async Task ExplicitRetryAfterIsRespectedEvenFor503()
    {
        var handler=new Server((_,_,_)=>{var response=new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);response.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(5));return Task.FromResult(response);});
        await Assert.ThrowsAsync<TranslatorException>(()=>new DeepLTranslator("fake",null,new HttpClient(handler)).TranslateAsync("Stay here."));Assert.Equal(1,handler.Calls);
    }
    [Fact]public async Task TimedOutFirstRequestDoesNotWaitForAnotherFullRequest()
    {
        var handler=new Server(async(_,_,token)=>{await Task.Delay(Timeout.Infinite,token);return Arabic();});using var http=new HttpClient(handler){Timeout=TimeSpan.FromMilliseconds(80)};
        var error=await Assert.ThrowsAsync<TranslatorException>(()=>new DeepLTranslator("fake",null,http).TranslateAsync("Stay here."));
        Assert.Equal("deepl_timeout",error.DetailCode);Assert.Equal(1,handler.Calls);
    }
    [Fact]public async Task RecoveryHasABoundedBudgetAndReportsItsOwnTimeout()
    {
        var handler=new Server(async(call,_,token)=>{if(call==1)throw new HttpRequestException("secret URL must not be logged");await Task.Delay(Timeout.Infinite,token);return Arabic();});
        var error=await Assert.ThrowsAsync<TranslatorException>(()=>new DeepLTranslator("fake",null,new HttpClient(handler)).TranslateAsync("Stay here."));
        Assert.Equal("deepl_recovery_timeout",error.DetailCode);Assert.Equal(2,handler.Calls);Assert.DoesNotContain("secret",error.Message);
    }
    [Fact]public async Task CallerCancellationDoesNotBecomeServiceFailureOrLaunchRetry()
    {
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler=new Server(async(_,_,token)=>{entered.SetResult();await Task.Delay(Timeout.Infinite,token);return Arabic();});
        var engine=new DeepLTranslator("fake",null,new HttpClient(handler));using var cancel=new CancellationTokenSource();var pending=engine.TranslateAsync("Stay here.",cancel.Token);await entered.Task;cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>pending);Assert.Null(engine.LastError);Assert.Equal(1,handler.Calls);
    }
    [Fact]public async Task MalformedReplyReportsShapeWithoutRetryingOrLeakingResponseText()
    {
        var handler=new Server((_,_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("not-json-private-provider-response")}));
        var error=await Assert.ThrowsAsync<TranslatorException>(()=>new DeepLTranslator("fake",null,new HttpClient(handler)).TranslateAsync("Stay here."));
        Assert.Equal("deepl_invalid_response",error.DetailCode);Assert.Equal(1,handler.Calls);
    }
    sealed class Output(string output):ITextTranslator{public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult(output);}
    static HttpResponseMessage Arabic()=>new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{translations=new[]{new{text="ابق هنا."}}}))};
    sealed class Server(Func<int,string,CancellationToken,Task<HttpResponseMessage>> reply):HttpMessageHandler
    {
        public int Calls;public List<string> Sources=[];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){var body=await request.Content!.ReadAsStringAsync(token);Sources.Add(body);return await reply(++Calls,body,token);}
    }
}
