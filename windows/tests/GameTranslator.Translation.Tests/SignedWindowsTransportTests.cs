// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameTranslator.Translation;
using Xunit;
public class SignedWindowsTransportTests
{
    const string Repo="Tariq-220/ArabicGamesTranslator";
    static readonly Version Current=new(0,5,49);
    sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
           => Task.FromResult(respond(request));
    }
    static WindowsOtaManifest.Artifact Artifact(byte[] bytes)=>new(Repo,"stable","v0.5.50",new(0,5,50),
       "ArabicGames-Windows-0.5.50-Full-Install.zip",bytes.Length,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    static string Metadata(WindowsOtaManifest.Artifact a)=>JsonSerializer.Serialize(new{tag_name=a.Tag,draft=false,prerelease=a.Channel!="stable",
        assets=new[]{new{name=a.Asset,size=a.Size,digest="sha256:"+a.Sha256,browser_download_url=WindowsOtaManifest.AssetUri(a).AbsoluteUri}}});
    static byte[] Signed(ECDsa key,WindowsOtaManifest.Artifact a)=>JsonSerializer.SerializeToUtf8Bytes(new{
        format=WindowsOtaManifest.Domain,repository=a.Repository,channel=a.Channel,tag=a.Tag,version=a.Version.ToString(3),
        asset=a.Asset,size=a.Size,sha256=a.Sha256,signature=Convert.ToBase64String(key.SignData(WindowsOtaManifest.Canonical(a),HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence))});
    [Theory] [InlineData("missing")] [InlineData("wrong-key")] [InlineData("redirect")] [InlineData("tampered")]
    public async Task RejectBeforeZipDownload(string scenario)
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var a=Artifact(new byte[]{1,2,3});int zipRequests=0;
        using var http=new HttpClient(new Handler(r=>{
           var url=r.RequestUri!;
           if(url.Host=="api.github.com")return new(HttpStatusCode.OK){Content=new StringContent(Metadata(a))};
           if(url==WindowsOtaManifest.ManifestUri(a)) {
              if(scenario=="missing")return new(HttpStatusCode.NotFound);
              if(scenario=="redirect"){var resp=new HttpResponseMessage(HttpStatusCode.Redirect);resp.Headers.Location=new("https://evil.invalid/file");return resp;}
              return new(HttpStatusCode.OK){Content=new ByteArrayContent(Signed(scenario=="wrong-key"?other:key,scenario=="tampered"?a with{Size=4}:a))};
           }
           zipRequests++;return new(HttpStatusCode.OK){Content=new ByteArrayContent(new byte[]{1,2,3})};
        }));
        var client=SignedGitHubUpdateClient.ForTest(Repo,Current,false,key.ExportSubjectPublicKeyInfo(),http);
        await Assert.ThrowsAsync<InvalidDataException>(()=>client.CheckAsync());
        Assert.Equal(0,zipRequests);
    }
    [Fact] public async Task SignedArchiveIsRecheckedImmediatelyBeforeInstall()
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var bytes=new byte[]{1,2,3};var a=Artifact(bytes);int zipRequests=0;
        using var http=new HttpClient(new Handler(r=>{
            var url=r.RequestUri!;
            if(url.Host=="api.github.com")return new(HttpStatusCode.OK){Content=new StringContent(Metadata(a))};
            if(url==WindowsOtaManifest.ManifestUri(a))return new(HttpStatusCode.OK){Content=new ByteArrayContent(Signed(key,a))};
            zipRequests++;return new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
        }));
        var client=SignedGitHubUpdateClient.ForTest(Repo,Current,false,key.ExportSubjectPublicKeyInfo(),http);
        var ticket=await client.CheckAsync();Assert.NotNull(ticket);Assert.Equal(0,zipRequests);
        var folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));var path=Path.Combine(folder,"test.zip");
        try{
            await client.DownloadAsync(ticket!,path);
            Assert.Equal(1,zipRequests);
            await client.VerifyArchiveAsync(ticket!,path);
            File.WriteAllBytes(path,new byte[]{4,2,3});
            await Assert.ThrowsAsync<InvalidDataException>(()=>client.VerifyArchiveAsync(ticket!,path));
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    [Fact] public async Task RecoveryIsExplicitFullOnlyAndMonotonic()
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var bytes=new byte[]{1,2,3}; var normal=Artifact(bytes);
        var recovery=normal with {Channel="recovery",Tag="recovery-0.5.51",Version=new(0,5,51),Asset="ArabicGames-Windows-0.5.51-Full-Install.zip"};
        var old=recovery with {Tag="recovery-0.5.49",Version=Current,Asset="ArabicGames-Windows-0.5.49-Full-Install.zip"};
        int zipRequests=0;
        using var http=new HttpClient(new Handler(r=>{
            var url=r.RequestUri!;
            if(url.Host=="api.github.com")return new(HttpStatusCode.OK){Content=new StringContent(url.AbsolutePath.EndsWith("/latest")?Metadata(normal):"["+Metadata(recovery)+","+Metadata(normal)+","+Metadata(old)+"]")};
            if(url==WindowsOtaManifest.ManifestUri(normal))return new(HttpStatusCode.OK){Content=new ByteArrayContent(Signed(key,normal))};
            if(url==WindowsOtaManifest.ManifestUri(recovery))return new(HttpStatusCode.OK){Content=new ByteArrayContent(Signed(key,recovery))};
            zipRequests++;return new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
        }));
        var ordinary=SignedGitHubUpdateClient.ForTest(Repo,Current,true,key.ExportSubjectPublicKeyInfo(),http);
        var manual=SignedGitHubUpdateClient.ForTest(Repo,Current,false,key.ExportSubjectPublicKeyInfo(),http,recoveryOnly:true);
        var normalTicket=await ordinary.CheckAsync();var recoveryTicket=await manual.CheckAsync();
        Assert.NotNull(normalTicket);Assert.NotNull(recoveryTicket);
        Assert.Equal("stable",normalTicket!.Artifact.Channel);
        Assert.Equal("recovery",recoveryTicket!.Artifact.Channel);
        Assert.Equal(new Version(0,5,51),recoveryTicket.Version);
        Assert.Equal(0,zipRequests);
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".zip");
        try {
            await Assert.ThrowsAsync<InvalidDataException>(()=>ordinary.DownloadAsync(recoveryTicket,path));
            await Assert.ThrowsAsync<InvalidDataException>(()=>manual.DownloadAsync(normalTicket,path));
            await manual.DownloadAsync(recoveryTicket,path);
            await manual.VerifyArchiveAsync(recoveryTicket,path);
            Assert.Equal(1,zipRequests);
        } finally {if(File.Exists(path))File.Delete(path);}
        Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Verify(Signed(key,old),old,key.ExportSubjectPublicKeyInfo(),Current));
        Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Canonical(recovery with {Asset="ArabicGames-Windows-0.5.51-Update.zip"}));
    }
    [Fact] public async Task RecoveryIgnoresDraftWrongChannelAndOlderRelease()
    {
        using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var normal=Artifact(new byte[]{1});
        var old=normal with{Channel="recovery",Tag="recovery-0.5.49",Version=Current,Asset="ArabicGames-Windows-0.5.49-Full-Install.zip"};
        var newer=normal with{Channel="recovery",Tag="recovery-0.5.50"};
        var draft=Metadata(newer).Replace("\"draft\":false","\"draft\":true");
        var patch=Metadata(newer).Replace("-Full-Install.zip","-Update.zip");
        using var http=new HttpClient(new Handler(r=>{
            Assert.Equal("api.github.com",r.RequestUri!.Host);
            return new(HttpStatusCode.OK){Content=new StringContent("["+Metadata(normal)+","+Metadata(old)+","+draft+","+patch+"]")};
        }));
        var manual=SignedGitHubUpdateClient.ForTest(Repo,Current,false,key.ExportSubjectPublicKeyInfo(),http,recoveryOnly:true);
        Assert.Null(await manual.CheckAsync());
    }
}
