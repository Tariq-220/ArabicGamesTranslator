// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using GameTranslator.Core;
namespace GameTranslator.Translation.Tests;

public sealed class OfflineArabicModelTests
{
    [Fact]
    public void ArabicPackageIsVersionedAndAllDataFilesPinned()
    {
        Assert.Equal(4,OfflineArabicModel.Files.Count);
        Assert.Equal(242445833L,OfflineArabicModel.Files.Sum(f=>f.Size));
        foreach(var file in OfflineArabicModel.Files){
            Assert.Equal("https",file.Url.Scheme);
            Assert.Equal("huggingface.co",file.Url.Host);
            Assert.Contains("/resolve/"+OfflineArabicModel.Revision+"/",file.Url.AbsoluteUri);
            Assert.Matches("^[a-f0-9]{64}$",file.Sha256);
            Assert.True(file.Size>0);
            Assert.Contains(Path.GetExtension(file.Name),new[]{".onnx",".spm",".json"});
        }
        Assert.Contains("CC BY 4.0",OfflineArabicModel.LicenseDescription);
    }
    [Fact]
    public async Task MissingPackageCannotSilentlyDownloadOrUseRemoteTranslation()
    {
        var root=Path.Combine(Path.GetTempPath(),"dex-opus-"+Guid.NewGuid().ToString("N"));
        using var handler=new NoRequests();using var http=new HttpClient(handler);
        try{
            using var model=new OfflineArabicModel(root,http);
            Assert.False(model.Installed);
            Assert.False(await model.VerifyAsync());
            var error=await Assert.ThrowsAsync<TranslatorException>(()=>model.CreateTranslator().TranslateAsync("Open the door."));
            Assert.Equal(TranslatorStatus.NeedsDownload,error.Status);
            Assert.Equal(0,handler.Requests);
            Assert.False(Directory.Exists(root));
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
    private sealed class NoRequests:HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {Requests++;throw new InvalidOperationException("Offline inference must not use the network");}
    }
}
