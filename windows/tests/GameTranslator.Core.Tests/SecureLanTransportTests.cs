// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using GameTranslator.Core;
using Xunit;
using Xunit.Abstractions;
namespace GameTranslator.Core.Tests;

public sealed class SecureLanTransportTests
{
    private readonly ITestOutputHelper output;
    public SecureLanTransportTests(ITestOutputHelper output)=>this.output=output;
    private static IPAddress PrivateInterface() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)
            .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
            .First(a=>LegacyLanLease.TryPrivateIPv4(a.ToString(),out _));
    private static HttpClient PinnedClient(IPAddress peer,string pin)
    {
        var handler=new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false, SslProtocols=SslProtocols.Tls12|SslProtocols.Tls13 };
        handler.ServerCertificateCustomValidationCallback=(_,cert,_,errors)=>
            cert is not null && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors)==SslPolicyErrors.None &&
            cert.NotBefore.ToUniversalTime()<=DateTime.UtcNow&&cert.NotAfter.ToUniversalTime()>DateTime.UtcNow&&
            CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData),Convert.FromHexString(pin));
        return new HttpClient(handler){Timeout=TimeSpan.FromSeconds(12)};
    }
    private static async Task<HttpResponseMessage> Send(HttpClient client,string root,string method,string route,params (string Name,string Value)[] headers)
    {
        using var request=new HttpRequestMessage(new HttpMethod(method),root+route);
        foreach(var h in headers)request.Headers.TryAddWithoutValidation(h.Name,h.Value);
        return await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead);
    }
    private static async Task<string> Challenge(HttpClient c,string root,string id,string path)
    {
        using var response=await Send(c,root,"GET","/v2/challenge",("X-Dex-Id",id),("X-Dex-Path",path));
        Assert.Equal(HttpStatusCode.OK,response.StatusCode);
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("nonce").GetString()!;
    }
    [Fact]
    public void TemporaryWindowsIdentityIsNotInTrustStoresAndExactOwnedKeyIsDeletedOnDispose()
    {
        if(!OperatingSystem.IsWindows())return; // Windows-only condition; Linux interop is separate.
        var ip=PrivateInterface();using var sender=new SubtitleServer(0);
        var before=StoreSnapshot();
        var secure=sender.StartSecureReceiver(ip.ToString());
        string pin=secure.CertificateSha256;
        var probe=secure.CaptureWindowsTemporaryKeyProbe();Assert.NotNull(probe);Assert.True(probe!());
        Assert.Equal(before,StoreSnapshot());
        Assert.DoesNotContain(StoreSnapshot(),entry=>entry.EndsWith(":"+pin,StringComparison.Ordinal));
        Assert.True(sender.StopSecureReceiver());
        Assert.True(secure.CleanupSucceeded);
        Assert.False(probe!()); // actual current-user CNG container is no longer present
        Assert.Equal(before,StoreSnapshot());
        Assert.DoesNotContain(StoreSnapshot(),entry=>entry.EndsWith(":"+pin,StringComparison.Ordinal));
    }
    private static string[] StoreSnapshot()
    {
        var fingerprints=new List<string>();
        foreach(StoreLocation location in new[]{StoreLocation.CurrentUser,StoreLocation.LocalMachine})
        foreach(StoreName name in new[]{StoreName.My,StoreName.Root,StoreName.TrustedPeople,StoreName.CertificateAuthority})
        {
            using var store=new X509Store(name,location);
            try{store.Open(OpenFlags.ReadOnly|OpenFlags.OpenExistingOnly);}
            catch(CryptographicException) when(name is StoreName.TrustedPeople or StoreName.CertificateAuthority)
            {fingerprints.Add(location+"/"+name+":unavailable");continue;}
            foreach(var cert in store.Certificates)
            {
                using(cert)fingerprints.Add(location+"/"+name+":"+Convert.ToHexStringLower(SHA256.HashData(cert.RawData)));
            }
        }
        return fingerprints.Order(StringComparer.Ordinal).ToArray();
    }
    [Fact]
    public async Task ActualPinnedTlsEnrollmentAuthenticationReplayAndRevocation()
    {
        var ip=PrivateInterface();
        var storesBefore=OperatingSystem.IsWindows()?StoreSnapshot():Array.Empty<string>();
        using var sender=new SubtitleServer(0,TimeSpan.FromMilliseconds(100));
        await sender.StartAsync();
        // Secure start cannot silently retain previous permission or fall back to HTTP.
        Assert.True(sender.EnableTemporaryTrustedLegacyLan(ip.ToString()));
        var secure=sender.StartSecureReceiver(ip.ToString());
        secure.TransportDiagnostic=output.WriteLine;
        Assert.False(sender.EnableTemporaryTrustedLegacyLan(ip.ToString()));
        using var offer=secure.PrepareLocallyApprovedEnrollment(ip.ToString());
        string root=$"https://{offer.Address}:{offer.Port}",token=Convert.ToHexStringLower(offer.CopyEnrollmentToken());
        using var client=PinnedClient(ip,offer.CertificateSha256);
        using(var denied=await Send(client,root,"GET","/v2/events"))Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        using(var wrong=PinnedClient(ip,new string('0',64)))
            await Assert.ThrowsAsync<HttpRequestException>(()=>wrong.GetAsync(root+"/v2/events"));
        using(var plain=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(8)})
            await Assert.ThrowsAsync<HttpRequestException>(()=>plain.GetAsync($"http://{ip}:{offer.Port}/v2/events"));
        using(var denied=await Send(client,root,"GET","/v2/events"))Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        using(var denied=await Send(client,root,"GET","/events"))Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        using(var denied=await Send(client,root,"POST","/v2/enroll",("X-Dex-Device",offer.DeviceId),("X-Dex-Enroll",new string('0',64))))
            Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        string id;byte[] key;
        using(var enrolled=await Send(client,root,"POST","/v2/enroll",("X-Dex-Device",offer.DeviceId),("X-Dex-Enroll",token)))
        {
            Assert.Equal(HttpStatusCode.OK,enrolled.StatusCode);
            Assert.False(enrolled.Headers.Contains("Access-Control-Allow-Origin"));
            using var doc=JsonDocument.Parse(await enrolled.Content.ReadAsStringAsync());
            id=doc.RootElement.GetProperty("id").GetString()!;key=Convert.FromHexString(doc.RootElement.GetProperty("key").GetString()!);
        }
        try
        {
            using(var replay=await Send(client,root,"POST","/v2/enroll",("X-Dex-Device",offer.DeviceId),("X-Dex-Enroll",token)))
                Assert.Equal(HttpStatusCode.Forbidden,replay.StatusCode);
            var nonce=await Challenge(client,root,id,"/v2/latest");
            var proof=LanV2Sessions.Proof(key,id,nonce,"/v2/latest");
            using(var okay=await Send(client,root,"GET","/v2/latest",("X-Dex-Id",id),("X-Dex-Nonce",nonce),("X-Dex-Proof",proof)))
                Assert.Equal(HttpStatusCode.OK,okay.StatusCode);
            using(var replay=await Send(client,root,"GET","/v2/latest",("X-Dex-Id",id),("X-Dex-Nonce",nonce),("X-Dex-Proof",proof)))
                Assert.Equal(HttpStatusCode.Forbidden,replay.StatusCode);
            nonce=await Challenge(client,root,id,"/v2/latest");
            proof=LanV2Sessions.Proof(key,id,nonce,"/v2/latest");
            using(var route=await Send(client,root,"GET","/v2/events",("X-Dex-Id",id),("X-Dex-Nonce",nonce),("X-Dex-Proof",proof)))
                Assert.Equal(HttpStatusCode.Forbidden,route.StatusCode);
            using(var query=await Send(client,root,"GET","/v2/latest?id="+id))Assert.Equal(HttpStatusCode.Forbidden,query.StatusCode);
            var streamNonce=await Challenge(client,root,id,"/v2/events");
            using var events=await Send(client,root,"GET","/v2/events",("X-Dex-Id",id),("X-Dex-Nonce",streamNonce),("X-Dex-Proof",LanV2Sessions.Proof(key,id,streamNonce,"/v2/events")));
            Assert.Equal(HttpStatusCode.OK,events.StatusCode);
            Assert.Equal(1,sender.ConnectedClients);
            Assert.Equal(ip.ToString(),sender.LastClientAddress);
            using var reader=new StreamReader(await events.Content.ReadAsStreamAsync());
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            sender.SendSubtitle("SYNTHETIC_SECURE_CAPTION");
            string? line;
            do{line=await reader.ReadLineAsync(timeout.Token);Assert.NotNull(line);}while(!line!.Contains("SYNTHETIC_SECURE_CAPTION",StringComparison.Ordinal));
            sender.SendSpeech([0x41,0x42],100);
            do{line=await reader.ReadLineAsync(timeout.Token);Assert.NotNull(line);}while(!line!.Contains("/v2/audio/",StringComparison.Ordinal));
            using var speech=JsonDocument.Parse(line!["data: ".Length..]);
            string audioPath=speech.RootElement.GetProperty("url").GetString()!;
            nonce=await Challenge(client,root,id,audioPath);
            using(var audio=await Send(client,root,"GET",audioPath,("X-Dex-Id",id),("X-Dex-Nonce",nonce),("X-Dex-Proof",LanV2Sessions.Proof(key,id,nonce,audioPath))))
            {Assert.Equal(HttpStatusCode.OK,audio.StatusCode);Assert.Equal(new byte[]{0x41,0x42},await audio.Content.ReadAsByteArrayAsync(timeout.Token));}
            secure.Revoke(id);
            Assert.Equal(0,sender.ConnectedClients);
            sender.SendSubtitle("MUST_NOT_ARRIVE");
            try{while((line=await reader.ReadLineAsync(timeout.Token))!=null)Assert.DoesNotContain("MUST_NOT_ARRIVE",line);}
            catch(IOException){/* revoked transport closed */}
            using var after=await Send(client,root,"GET","/v2/challenge",("X-Dex-Id",id),("X-Dex-Path","/v2/latest"));
            Assert.Equal(HttpStatusCode.Forbidden,after.StatusCode);
        }
        finally{CryptographicOperations.ZeroMemory(key);}
        var cleanupProbe=secure.CaptureWindowsTemporaryKeyProbe();
        if(cleanupProbe is not null)Assert.True(cleanupProbe());
        Assert.True(sender.StopSecureReceiver());
        if(cleanupProbe is not null)Assert.False(cleanupProbe());
        if(OperatingSystem.IsWindows())Assert.Equal(storesBefore,StoreSnapshot());
    }
}
