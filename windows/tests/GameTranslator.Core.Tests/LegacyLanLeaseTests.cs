// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using GameTranslator.Core;
using Xunit;
namespace GameTranslator.Core.Tests;

public sealed class LegacyLanLeaseTests
{
    private static readonly IPAddress Peer = IPAddress.Parse("192.168.1.20");
    private static readonly IPAddress Other = IPAddress.Parse("192.168.1.21");
    private const string Headers = "GET /events HTTP/1.1\r\nHost: 192.168.1.10:8787";
    [Fact]
    public void EverySensitiveAliasDeniedBeforeExplicitGrant()
    {
        var lease = new LegacyLanLease();
        string[] paths = ["/events", "/events?viewer=obs", "/screen", "/obs", "/speech/1.wav", "/voices/male_1.wav", "/dex-tizen/challenge?device=x", "/dex-tizen/events?token=x", "/v2/events", "/arbitrary-file"];
        foreach (var path in paths)
        foreach (var method in new[]{"GET","POST","OPTIONS"})
            Assert.False(lease.AllowsRequest(Peer, Headers, method, path));
        Assert.True(lease.AllowsRequest(Peer, Headers, "GET", "/hello"));
        Assert.False(lease.AllowsRequest(Peer, Headers, "GET", "/hello?extra=1"));
    }
    [Fact]
    public void GrantIsExactTemporaryAndNotInherited()
    {
        long now = 1;
        var lease = new LegacyLanLease(() => now);
        Assert.False(lease.Grant("192.168.001.020"));
        Assert.False(lease.Grant("8.8.8.8"));
        Assert.False(lease.Grant("127.0.0.1"));
        Assert.False(lease.Grant("::ffff:192.168.1.20"));
        Assert.True(lease.Grant(Peer.ToString()));
        Assert.True(lease.Allows(Peer));
        Assert.True(lease.Allows(Peer.MapToIPv6()));
        Assert.False(lease.Allows(Other));
        lease.RetainOnly(Peer.ToString()); Assert.True(lease.Allows(Peer));
        lease.RetainOnly(Other.ToString()); Assert.False(lease.Allows(Peer));
        Assert.True(lease.Grant(Peer.ToString()));
        now += LegacyLanLease.DurationMs;
        Assert.False(lease.Allows(Peer));
        Assert.True(lease.Grant(Other.ToString()));
        Assert.False(lease.Allows(Peer));
        Assert.True(lease.Allows(Other));
        lease.Revoke();
        Assert.False(lease.Allows(Other));
        Assert.True(lease.Allows(IPAddress.Loopback));
    }
    [Fact]
    public void RejectsUnrelatedBrowserOriginSpoofingAndNoncanonicalRequests()
    {
        var lease = new LegacyLanLease();
        Assert.True(lease.Grant(Peer.ToString()));
        Assert.True(lease.AllowsRequest(Peer,Headers,"GET","/events"));
        Assert.True(lease.AllowsRequest(Peer,Headers+"\r\nOrigin: null","GET","/events"));
        Assert.True(lease.AllowsRequest(Peer,Headers+"\r\nOrigin: http://192.168.1.10:8787","GET","/events"));
        Assert.False(lease.AllowsRequest(Peer,Headers+"\r\nOrigin: http://192.168.1.10:9999","GET","/events"));
        Assert.False(lease.AllowsRequest(Peer,Headers+"\r\nOrigin: http://192.168.1.21:8787","GET","/events"));
        Assert.False(lease.AllowsRequest(Other,Headers+"\r\nX-Forwarded-For: 192.168.1.20","GET","/events"));
        Assert.False(lease.AllowsRequest(Peer,Headers+"\r\nOrigin: null\r\nOrigin: null","GET","/events"));
        Assert.False(lease.AllowsRequest(Peer,Headers+"\r\nTransfer-Encoding: chunked","GET","/events"));
        Assert.False(lease.AllowsRequest(Peer,Headers+"\r\nContent-Length: 1","GET","/events"));
        Assert.False(lease.AllowsRequest(Peer,Headers,"GET","//events"));
        Assert.False(lease.AllowsRequest(Peer,Headers,"GET","/events?viewer=obs"));
        Assert.False(lease.AllowsRequest(Peer,Headers,"GET","/obs"));
        Assert.False(lease.AllowsRequest(Peer,Headers,"GET","/events#bad"));
        Assert.False(lease.AllowsRequest(Peer,Headers,"PUT","/events"));
        Assert.False(lease.AllowsRequest(IPAddress.Loopback,Headers+"\r\nOrigin: null","GET","/obs"));
        Assert.True(lease.AllowsRequest(IPAddress.Loopback,Headers,"GET","/obs"));
    }
    [Fact]
    public async Task RealLanSocketDeniesThenAllowsSelectedPeerAndRevocationClosesStream()
    {
        var ip = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n=>n.OperationalStatus==OperationalStatus.Up)
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
            .Select(a=>a.Address).FirstOrDefault(a=>LegacyLanLease.TryPrivateIPv4(a.ToString(),out _));
        // This is a real transport test; report absence of an RFC1918 interface rather
        // than treating a loopback-only fixture as proof of LAN security.
        Assert.NotNull(ip);
        using var server = new SubtitleServer(0,TimeSpan.FromMilliseconds(50));
        int port = await server.StartAsync();
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var handler = new SocketsHttpHandler { UseProxy=false, ConnectCallback=async (context,token) =>
        {
            var tcp = new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            try { tcp.Bind(new IPEndPoint(ip!,0)); await tcp.ConnectAsync(context.DnsEndPoint,token); return new NetworkStream(tcp,true); }
            catch { tcp.Dispose(); throw; }
        }};
        using var client = new HttpClient(handler);
        string root = $"http://{ip}:{port}";
        server.Publish([0x41,0x42],"/speech/test.wav");
        using(var hello=await client.GetAsync(root+"/hello",budget.Token)) Assert.Equal(HttpStatusCode.OK,hello.StatusCode);
        foreach(string route in new[]{"/events","/screen","/speech/test.wav","/dex-tizen/events"})
        {
            using var denied=await client.GetAsync(root+route,budget.Token);
            Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        }
        Assert.True(server.EnableTemporaryTrustedLegacyLan(ip!.ToString()));
        using(var file=await client.GetAsync(root+"/speech/test.wav",budget.Token))
        {
            Assert.Equal(HttpStatusCode.OK,file.StatusCode);
            Assert.Equal(new byte[]{0x41,0x42},await file.Content.ReadAsByteArrayAsync(budget.Token));
        }
        using var streamResponse=await client.GetAsync(root+"/events",HttpCompletionOption.ResponseHeadersRead,budget.Token);
        Assert.Equal(HttpStatusCode.OK,streamResponse.StatusCode);
        using var stream=await streamResponse.Content.ReadAsStreamAsync(budget.Token);
        using var reader=new StreamReader(stream);
        server.SendSubtitle("SYNTHETIC_TEST_LINE");
        string? line;
        do { line=await reader.ReadLineAsync(budget.Token); Assert.NotNull(line); } while(!line!.Contains("SYNTHETIC_TEST_LINE",StringComparison.Ordinal));
        server.RevokeTemporaryTrustedLegacyLan();
        // Pending frames already written before revoke may be buffered, but new sends must
        // never appear; the underlying socket is synchronously closed.
        server.SendSubtitle("MUST_NOT_ARRIVE");
        try { while((line=await reader.ReadLineAsync(budget.Token))!=null) Assert.DoesNotContain("MUST_NOT_ARRIVE",line); }
        catch(IOException) { /* socket closed mid-stream */ }
        Assert.Equal(0,server.ConnectedClients);
        using var after=await client.GetAsync(root+"/speech/test.wav",budget.Token);
        Assert.Equal(HttpStatusCode.Forbidden,after.StatusCode);
    }
}
