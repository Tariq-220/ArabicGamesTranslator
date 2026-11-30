using System.Net;
using System.Text;
using System.Text.Json;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;

public class SceneAndDialogueTests_073
{
    [Fact]public async Task PartlyTransliteratedUnknownActorDoesNotTriggerAProviderRetryOrHideTheBody()
    {
        var engine=new Output("صديق Quinn: لا تحضر 3 سيارات.");var profile=new ProfileTranslator(engine,"GTA6");
        const string source="Quinn Friend: Do not bring 3 cars.";
        var result=await profile.TranslateAsync(source);
        Assert.Equal("لا تحضر 3 سيارات.",ArabicGameNames.Dialogue(source,result));Assert.Equal(1,engine.Calls);
    }
    [Fact]public async Task EnglishInsideTheBodyRemainsAnError()
        =>await Assert.ThrowsAsync<TranslatorException>(()=>new ProfileTranslator(new Output("صديق Quinn: هل أنت ready؟"),"GTA6").TranslateAsync("Quinn Friend: Are you ready?"));

    [Fact]public async Task TwoRepliesIncludingAnAccentedNameRemainSeparateInOneDeepLRequest()
    {
        const string source="Quinn Friend: Stay here.\nAndrés: Do not bring 3 cars?";
        Assert.Contains("\nAndrés:",ArabicOutputQuality.DialogueInput(source));
        var handler=new Server();using var http=new HttpClient(handler);var profile=new ProfileTranslator(new DeepLTranslator("fake:fx",null,http,validateArabic:true),"GTA6");
        var result=ArabicGameNames.Dialogue(source,await profile.TranslateAsync(source));
        Assert.Equal("ابق هنا.\nلا تحضر 3 سيارات؟",result);Assert.Equal(1,handler.Calls);Assert.Equal(2,handler.Items);
    }
    sealed class Output(string output):ITextTranslator{public int Calls;public Task<string> TranslateAsync(string source,CancellationToken token=default){Calls++;return Task.FromResult(output);}}
    sealed class Server:HttpMessageHandler
    {
        public int Calls,Items;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Calls++;using var json=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));Items=json.RootElement.GetProperty("text").GetArrayLength();
            return new(HttpStatusCode.OK){Content=new StringContent("{\"translations\":[{\"text\":\"ابق هنا.\"},{\"text\":\"لا تحضر 3 سيارات؟\"}]}",Encoding.UTF8,"application/json")};
        }
    }
}
