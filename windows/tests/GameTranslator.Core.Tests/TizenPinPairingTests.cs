// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Text.Json;
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;

public class TizenPinPairingTests
{
    private const string Device="0123456789abcdef0123456789abcdef";
    private static string Url(int port,string path)=>$"http://127.0.0.1:{port}/dex-tizen/{path}";
    private static async Task<string> Nonce(HttpClient http,int port)
    {
        var doc=JsonDocument.Parse(await http.GetStringAsync(Url(port,"challenge?device="+Device)));
        return doc.RootElement.GetProperty("nonce").GetString()!;
    }
    [Fact]
    public async Task UserInitiatedPairingAndAuthenticatedStreamThenForget()
    {
        using var server=new SubtitleServer(0);
        int port=await server.StartAsync();
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(8)};
        Assert.Equal(HttpStatusCode.NotFound,(await http.GetAsync(Url(port,"challenge?device="+Device))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await http.GetAsync(Url(port,"events?token="+new string('0',64)))).StatusCode);
        var compared=server.TizenPairing.PairAsync("482913",TimeSpan.FromSeconds(8));
        string nonce=await Nonce(http,port);
        string proof=TizenPinPairing.Proof("482913",nonce,Device,"offer");
        var reply=await http.PostAsync(Url(port,$"offer?device={Device}&nonce={nonce}&proof={proof}"),null);
        Assert.Equal(HttpStatusCode.OK,reply.StatusCode);
        using var doc=JsonDocument.Parse(await reply.Content.ReadAsStringAsync());
        string token=doc.RootElement.GetProperty("token").GetString()!;
        Assert.Equal(TizenPinPairing.Proof("482913",nonce,Device,"accept|"+token),doc.RootElement.GetProperty("serverProof").GetString());
        Assert.Equal(token,(await compared)?.Token);
        Assert.Equal(HttpStatusCode.OK,(await http.GetAsync(Url(port,"status?token="+token))).StatusCode);
        string resumeNonce=new string('e',32),resumeProof=TizenPinPairing.Proof(token,resumeNonce,Device,"resume");
        using var resumedReply=await http.GetAsync(Url(port,$"resume?device={Device}&nonce={resumeNonce}&proof={resumeProof}"));
        Assert.Equal(HttpStatusCode.OK,resumedReply.StatusCode);
        using var resumed=JsonDocument.Parse(await resumedReply.Content.ReadAsStringAsync());
        Assert.Equal(TizenPinPairing.Proof(token,resumeNonce,Device,"resumed"),resumed.RootElement.GetProperty("serverProof").GetString());

        using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var stream=await http.GetAsync(Url(port,"events?token="+token),HttpCompletionOption.ResponseHeadersRead,budget.Token);
        using var reader=new StreamReader(await stream.Content.ReadAsStreamAsync(budget.Token));
        Assert.Equal(HttpStatusCode.OK,stream.StatusCode);
        server.SendSubtitle("authenticated-tizen");
        while(await reader.ReadLineAsync(budget.Token) is {} line)if(line.Contains("authenticated-tizen"))break;
        Assert.Equal(HttpStatusCode.OK,(await http.PostAsync(Url(port,"forget?token="+token),null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await http.GetAsync(Url(port,"status?token="+token))).StatusCode);
        // Legacy Android/LG/OBS endpoint remains compatible.
        using var legacy=await http.GetAsync($"http://127.0.0.1:{port}/events",HttpCompletionOption.ResponseHeadersRead,budget.Token);
        Assert.Equal(HttpStatusCode.OK,legacy.StatusCode);
    }
    [Fact]
    public async Task WrongCodeRateLimitedAndExpiredWindowCloses()
    {
        using var server=new SubtitleServer(0); int port=await server.StartAsync();
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(8)};
        var paired=server.TizenPairing.PairAsync("482913",TimeSpan.FromSeconds(2));
        for(int i=0;i<5;i++){
            string nonce=await Nonce(http,port),proof=TizenPinPairing.Proof("111111",nonce,Device,"offer");
            var reply=await http.PostAsync(Url(port,$"offer?device={Device}&nonce={nonce}&proof={proof}"),null);
            Assert.Equal(i==4?(HttpStatusCode)429:HttpStatusCode.Forbidden,reply.StatusCode);
        }
        Assert.Equal((HttpStatusCode)429,(await http.GetAsync(Url(port,"challenge?device="+Device))).StatusCode);
        Assert.Null(await paired);
        Assert.Equal(HttpStatusCode.NotFound,(await http.GetAsync(Url(port,"challenge?device="+Device))).StatusCode);
    }
    [Fact]
    public async Task EncryptedStoreReceiptCanRestoreSessionAndRevoke()
    {
        var first=new TizenPinPairing(); TizenPinPairing.Saved? saved=null;
        first.SessionChanged+=value=>saved=value;
        var pending=first.PairAsync("482913");
        var ip=IPAddress.Loopback;string nonce=first.RequestChallenge(Device,ip).Nonce!;
        var offer=first.Offer(Device,nonce,TizenPinPairing.Proof("482913",nonce,Device,"offer"),ip);
        Assert.Equal(200,offer.Status); await pending;
        string token=offer.Pair!.Token;
        Assert.Equal(token,saved?.Token);first.Stop();
        var restored=new TizenPinPairing();restored.Restore(saved);
        Assert.Equal(true,restored.IsPaired(token));
        string nonce2=new string('a',32);
        Assert.Equal(TizenPinPairing.Proof(token,nonce2,Device,"resumed"),restored.Resume(Device,nonce2,TizenPinPairing.Proof(token,nonce2,Device,"resume")));
        restored.SessionChanged+=value=>saved=value;
        restored.Revoke();Assert.Null(saved);Assert.Equal(false,restored.IsPaired(token));
    }
    [Fact]
    public async Task ReplayCannotPairAndCancellationClosesWindow()
    {
        var pair=new TizenPinPairing();using var cancelled=new CancellationTokenSource();
        var pending=pair.PairAsync("482913",cancellationToken:cancelled.Token);
        var ip=IPAddress.Loopback;string nonce=pair.RequestChallenge(Device,ip).Nonce!;
        Assert.Equal(403,pair.Offer(Device,nonce,TizenPinPairing.Proof("482913",nonce,Device,"offer"),IPAddress.Parse("192.168.1.10")).Status);
        Assert.Equal(403,pair.Offer(Device,nonce,TizenPinPairing.Proof("482913",nonce,Device,"offer"),ip).Status);
        cancelled.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(async()=>await pending);
        Assert.Equal(404,pair.RequestChallenge(Device,ip).Status);
    }
}
