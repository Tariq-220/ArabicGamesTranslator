// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace GameTranslator.Translation.Tests;

public sealed class SharedReviewedTransportTests:IDisposable
{
    private const string Credential="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Ready="{\"format\":\"dex-pending-review-v2\",\"pending_private\":true,\"reviewed_only\":true,\"reviewer_configured\":true}";
    private const string Approved="{\"Game\":\"Grand Theft Auto VI\",\"English\":\"Head for the plane.\",\"Arabic\":\"توجّه إلى الطائرة.\",\"Method\":\"reviewed_dictionary\",\"Reviewed\":true}\n";
    private const string Source="Head for the plane.",Arabic="توجّه إلى الطائرة.";
    private readonly string folder=Path.Combine(Path.GetTempPath(),"dex-site-transport-"+Guid.NewGuid().ToString("N"));
    public SharedReviewedTransportTests()=>Directory.CreateDirectory(folder);
    public void Dispose()=>Directory.Delete(folder,true);
    private sealed class Handler:HttpMessageHandler
    {
        public string? Contract=Ready;
        public string Ack="{\"accepted\":1}";
        public string Pack=Approved;
        public readonly List<string> Routes=[];
        public string? Submitted;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
        {
            var route=request.RequestUri!.AbsolutePath;Routes.Add(route);
            if(route=="/v2/contract")
            {
                Assert.Null(request.Headers.Authorization);
                return new HttpResponseMessage(Contract is null?HttpStatusCode.NotFound:HttpStatusCode.OK){
                    Content=new StringContent(Contract??"{}",Encoding.UTF8,"application/json")};
            }
            if(route=="/v1/pack")
            {
                Assert.Null(request.Headers.Authorization);
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Pack,Encoding.UTF8,"application/x-ndjson")};
            }
            Assert.Equal("/v1/contribute",route);Assert.Equal(HttpMethod.Post,request.Method);
            Assert.Equal("Bearer",request.Headers.Authorization!.Scheme);Assert.Equal(Credential,request.Headers.Authorization!.Parameter);
            Submitted=await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Ack,Encoding.UTF8,"application/json")};
        }
    }
    [Fact]
    public async Task LegacyMissingOrIncompleteContractCannotSendEvenWithConsent()
    {
        foreach(string? contract in new[]{null,"{}",Ready.Replace("reviewer_configured\":true","reviewer_configured\":false")})
        {
            var handler=new Handler{Contract=contract};var transport=new SharedReviewedTransport(handler);
            var memory=new SharedDialogueMemory(folder,()=>Credential,true,transport.SubmitAsync,()=>transport.Ready);
            memory.BeginSession();memory.Offer("GTA6",Source,Arabic);await memory.EndSessionAsync();
            Assert.Equal(1,memory.PendingCount);Assert.Equal("/v2/contract",Assert.Single(handler.Routes));Assert.Null(handler.Submitted);
            Assert.False(memory.CanSubmit);memory.SetConsent(false);
        }
    }
    [Fact]
    public async Task VerifiedContractAndConsentSendOnlyFinishedSessionMinimalPairsAndExactAck()
    {
        var handler=new Handler();var transport=new SharedReviewedTransport(handler);
        var memory=new SharedDialogueMemory(folder,()=>Credential,true,transport.SubmitAsync,()=>transport.Ready);
        memory.BeginSession();memory.Offer("GTA6",Source,Arabic);
        Assert.Empty(handler.Routes);await memory.EndSessionAsync();
        Assert.Equal(new[]{"/v2/contract","/v1/contribute"},handler.Routes);
        Assert.Equal(0,memory.PendingCount);
        using var doc=JsonDocument.Parse(handler.Submitted!);
        var row=Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal(new[]{"arabic","game","source"},row.EnumerateObject().Select(p=>p.Name).Order().ToArray());
        Assert.Equal("gta6",row.GetProperty("game").GetString());
    }
    [Fact]
    public async Task PartialOrMalformedAckNeverDeletesBatchAndRetryRechecksContract()
    {
        var handler=new Handler{Ack="{\"accepted\":0}"};var transport=new SharedReviewedTransport(handler);
        var memory=new SharedDialogueMemory(folder,()=>Credential,true,transport.SubmitAsync);
        memory.BeginSession();memory.Offer("GTA6",Source,Arabic);await memory.EndSessionAsync();
        Assert.Equal(1,memory.PendingCount);
        handler.Ack="{\"accepted\":\"1\"}";await memory.RetryAsync();Assert.Equal(1,memory.PendingCount);
        handler.Contract=null;await memory.RetryAsync();Assert.Equal(1,memory.PendingCount);
        Assert.Equal(2,handler.Routes.Count(r=>r=="/v1/contribute"));
        handler.Contract=Ready;handler.Ack="{\"accepted\":1}";
        await memory.RetryAsync();Assert.Equal(0,memory.PendingCount);
    }
    [Fact]
    public async Task ReviewedPullNeedsNoContributionCredentialAndRejectsAnyUnreviewedPack()
    {
        var handler=new Handler();var memory=new SharedReviewedMemory(folder,new SharedReviewedTransport(handler));
        await memory.RefreshAsync(automatic:true,force:true);
        Assert.Equal(Arabic,memory.Find("GTA6",Source));Assert.Null(handler.Submitted);
        handler.Pack=Approved+Approved.Replace("\"Reviewed\":true","\"Reviewed\":false");
        await memory.RefreshAsync(automatic:true,force:true);
        Assert.Equal(Arabic,memory.Find("GTA6",Source));
        Assert.Contains("لم تُقبل",memory.Status);
        Assert.Single(Directory.GetFiles(folder));
    }
    [Fact]
    public void ReviewedMarkerDoesNotPermitPersonallyIdentifyingOrConflictingContent()
    {
        var sanitized=SharedReviewedMemory.ParseReviewed(Approved+Approved.Replace(Source,"Send to someone@example.com."));
        Assert.Single(sanitized);
        Assert.Throws<InvalidDataException>(()=>SharedReviewedMemory.ParseReviewed(Approved+Approved.Replace(Arabic,"اذهب إلى المطار.")));
        Assert.Throws<InvalidDataException>(()=>SharedReviewedMemory.ParseReviewed(Approved.Replace(",\"Reviewed\":true","")));
    }
}
