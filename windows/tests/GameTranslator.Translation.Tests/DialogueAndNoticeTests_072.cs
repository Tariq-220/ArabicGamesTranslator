using System.Net;
using System.Text;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;

public class DialogueAndNoticeTests_072
{
    [Fact]
    public async Task TransportTimeoutDoesNotLocallyDiscardTheNextReplyDuringACooldown()
    {
        var handler=new Server();using var http=new HttpClient(handler);var engine=new DeepLTranslator("fake:fx",null,http,validateArabic:true);var profile=new ProfileTranslator(engine,"GTA6");
        var failed=await Assert.ThrowsAsync<TranslatorException>(()=>profile.TranslateAsync("Yago: They said yes!"));
        Assert.Equal("deepl_timeout",failed.DetailCode);
        Assert.Equal("جيسون: أحسنت.",await profile.TranslateAsync("Jason: Well done."));Assert.Equal(2,handler.Calls);Assert.Null(engine.LastError);
    }
    [Fact]
    public async Task RecordedDialogueAndContextRetainFormalArabicAfterNamesAreRepaired()
    {
        var source=DialogueProfile.English("r Manuel: Sit Yago. Right out of the stands.„","GTA6");
        var result=await new ProfileTranslator(new Output("r مانويل: اجلس يا ياغو. مباشرةً من الأكشاك.„"),"GTA6").TranslateAsync(source);
        Assert.Equal("مانويل: اجلس يا ياغو. مباشرةً من الأكشاك.„",result);
        Assert.Equal("Jason: We should not bring 3 cars?",DialogueProfile.English("Jason: We should not bring 3 cars?","GTA6"));
    }
    sealed class Server:HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            if(++Calls==1)throw new TaskCanceledException("Synthetic transport timeout, never an API key.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"translations\":[{\"text\":\"أحسنت.\"}]}",Encoding.UTF8,"application/json")});
        }
    }
    sealed class Output(string output):ITextTranslator{public Task<string> TranslateAsync(string source,CancellationToken token=default)=>Task.FromResult(output);}
}
