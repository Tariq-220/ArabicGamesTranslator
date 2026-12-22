// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
namespace GameTranslator.Translation.Tests;

public class OtaChannelIntegrityTests
{
    private const string Repo="example-owner/ArabicGamesTranslator";
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>Task.FromResult(respond(request));
    }
    private static object Release(string tag,string version,bool prerelease,bool draft=false,long size=123)=>new{
        tag_name=tag,prerelease,draft,assets=new[]{
            new{name=$"ArabicGames-Windows-{version}-Update.zip",size,digest="sha256:"+new string('a',64),
                browser_download_url=$"https://github.com/{Repo}/releases/download/{tag}/ArabicGames-Windows-{version}-Update.zip"}
        }
    };
    [Fact]
    public async Task PreviewIncludesStableAndPreviewSelectsNewestEligibleVersion()
    {
        var json=JsonSerializer.Serialize(new[]{
            Release("v0.5.50","0.5.50",false),
            Release("v0.9.9","0.9.9",false,draft:true),
            Release("preview-0.9.8","0.9.8",true,draft:true),
            Release("preview-0.5.47","0.5.47",true),
            Release("preview-0.5.48","0.5.48",true),
            Release("preview-0.5.49","0.5.49",true)
        });
        using var http=new HttpClient(new Handler(r=>{
            Assert.Equal("https://api.github.com/repos/"+Repo+"/releases?per_page=30",r.RequestUri!.AbsoluteUri);
            return new(HttpStatusCode.OK){Content=new StringContent(json)};
        }));
        var client=new GitHubUpdateClient(Repo,http);
        var promoted=await client.CheckAsync(new Version("0.5.47"),preview:true);
        Assert.Equal(new Version("0.5.50"),promoted!.Version);
        Assert.Contains("/v0.5.50/",promoted.Url.AbsoluteUri);
        Assert.Null(await client.CheckAsync(new Version("0.5.50"),preview:true));
    }
    [Fact]
    public async Task PreviewUsesNewerPreviewInsteadOfOlderStableAndPrefersStableOnTie()
    {
        // Put the preview first so equal-version ordering cannot accidentally pass.
        var json=JsonSerializer.Serialize(new[]{
            Release("preview-0.5.49","0.5.49",true),
            Release("v0.5.48","0.5.48",false)
        });
        using var http=new HttpClient(new Handler(_=>new(HttpStatusCode.OK){Content=new StringContent(json)}));
        var client=new GitHubUpdateClient(Repo,http);
        var newer=await client.CheckAsync(new Version("0.5.47"),preview:true);
        Assert.Contains("/preview-0.5.49/",newer!.Url.AbsoluteUri);
        json=JsonSerializer.Serialize(new[]{
            Release("preview-0.5.49","0.5.49",true),
            Release("v0.5.49","0.5.49",false),
            Release("preview-0.5.99","0.5.99",false), // Invalid channel/tag pair.
            Release("v0.5.99","0.5.99",true)
        });
        var tie=await client.CheckAsync(new Version("0.5.47"),preview:true);
        Assert.Contains("/v0.5.49/",tie!.Url.AbsoluteUri);
        Assert.Null(await client.CheckAsync(new Version("0.5.49"),preview:true));
    }
    [Fact]
    public async Task StableUsesLatestRouteAndCannotSelectPreviewOrEqualVersion()
    {
        string json=JsonSerializer.Serialize(Release("v0.5.48","0.5.48",false));
        using var http=new HttpClient(new Handler(r=>{
            Assert.Equal("https://api.github.com/repos/"+Repo+"/releases/latest",r.RequestUri!.AbsoluteUri);
            return new(HttpStatusCode.OK){Content=new StringContent(json)};
        }));
        var client=new GitHubUpdateClient(Repo,http);
        Assert.Equal(new Version("0.5.48"),(await client.CheckAsync(new Version("0.5.47")))!.Version);
        Assert.Null(await client.CheckAsync(new Version("0.5.48")));
        json=JsonSerializer.Serialize(Release("preview-0.5.49","0.5.49",true));
        Assert.Null(await client.CheckAsync(new Version("0.5.47")));
    }
    [Fact]
    public async Task PromotedStableAssetStillRequiresMatchingDigest()
    {
        byte[] bytes=[1,2,3,4];
        using var http=new HttpClient(new Handler(r=>r.RequestUri!.Host=="api.github.com"
            ?new(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new[]{Release("v0.5.48","0.5.48",false,size:bytes.Length)}))}
            :new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)}));
        var client=new GitHubUpdateClient(Repo,http);
        var release=await client.CheckAsync(new Version("0.5.47"),preview:true);
        Assert.NotNull(release);
        var folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));var path=Path.Combine(folder,"update.zip");
        try{
            await Assert.ThrowsAsync<InvalidDataException>(()=>client.DownloadAsync(release!,path));
            Assert.False(File.Exists(path));Assert.False(File.Exists(path+".part"));
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
    [Theory][InlineData(-1)][InlineData(1)]
    public async Task WrongSizeRejectsEvenValidChecksumAndRemovesPartial(int sizeDelta)
    {
        byte[] bytes=[1,2,3,4];var digest=Convert.ToHexString(SHA256.HashData(bytes));
        var url=new Uri($"https://github.com/{Repo}/releases/download/v0.5.48/ArabicGames-Windows-0.5.48-Update.zip");
        using var http=new HttpClient(new Handler(_=>new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)}));
        var folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));var path=Path.Combine(folder,"update.zip");
        try{
            await Assert.ThrowsAsync<InvalidDataException>(()=>new GitHubUpdateClient(Repo,http).DownloadAsync(new(new("0.5.48"),url,bytes.Length+sizeDelta,digest),path));
            Assert.False(File.Exists(path));Assert.False(File.Exists(path+".part"));
        }finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
    }
}
