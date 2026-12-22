// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;

namespace GameTranslator.Translation;

/// <summary>Versioned CPU OPUS-MT English→Arabic package. The one-click downloader
/// acquires data only, never executable code, archives, Python or API credentials.</summary>
public sealed class OfflineArabicModel:IDisposable
{
    public const string Revision="d0118f36228ba00fb7ec2306ab5824fcd81e5c03";
    public const string ModelUrl="https://huggingface.co/onnx-community/opus-mt-en-ar";
    public const string UpstreamUrl="https://huggingface.co/Helsinki-NLP/opus-mt-en-ar";
    public const string LicenseUrl="https://creativecommons.org/licenses/by/4.0/";
    public const string LicenseDescription="CC BY 4.0 (onnx-community; int8 conversion), based on Helsinki-NLP OPUS-MT EN→AR (Apache 2.0).";
    private static ModelFile Pinned(string name,string path,long size,string sha)=>new(name,new Uri(ModelUrl+"/resolve/"+Revision+"/"+path),size,sha);
    public static IReadOnlyList<ModelFile> Files{get;}=Array.AsReadOnly(new[]{
        Pinned(ModelStore.EncoderFile,"onnx/encoder_model_int8.onnx",51749190,"ebce26ed64f2d6efd09098f5752f283ae7bdf593114d8e2add769f51a395d91b"),
        Pinned(ModelStore.DecoderFile,"onnx/decoder_model_merged_int8.onnx",187651988,"ae11f1426d824134ad3788bc44f09c7c8c42876c386bd7474cd181b262f82c89"),
        Pinned(ModelStore.SourceSpmFile,"source.spm",801074,"81ac8f4d4ee271f4109eac67560a31f9c2d555463ba5eb95c32c6deee8ae819d"),
        Pinned(ModelStore.VocabFile,"vocab.json",2243581,"8b74af9e4c1ec122b8d06362db6c38795e10ca2b0156b2110cf08d4716744b76")
    });
    public static OfflineArabicModel Default {get;}=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGames","Models"));
    private readonly ModelStore store;
    private readonly SemaphoreSlim gate=new(1,1);
    private readonly TranslationCache cache=new(limit:1024,targetLanguage:"ar");
    private readonly Translator translator;
    private OnnxMarianEngine? engine;
    private bool disposed;
    public OfflineArabicModel(string modelsRoot,HttpClient? http=null)
    {
        store=new(Path.Combine(modelsRoot,"opus-mt-en-ar-"+Revision),Files,http);
        translator=new(this);
    }
    public bool Installed=>store.IsInstalled; // size-present; actual use verifies SHA-256
    public long TotalBytes=>store.TotalBytes;
    public string InstallDirectory=>store.InstallDirectory;
    public ITextTranslator CreateTranslator()=>translator;

    public async Task<bool> VerifyAsync(CancellationToken ct=default)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try{ObjectDisposedException.ThrowIf(disposed,this);return await store.VerifyInstalledAsync(ct).ConfigureAwait(false);}
        finally{gate.Release();}
    }

    /// <summary>Only called by explicit download/repair UI. Valid files are reused;
    /// cancelled transfers keep their partial data for retry.</summary>
    public async Task DownloadAndVerifyAsync(IProgress<double>? progress,CancellationToken ct=default)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try{
            ObjectDisposedException.ThrowIf(disposed,this);
            engine?.Dispose();engine=null;
            await store.DownloadAsync(progress,ct).ConfigureAwait(false);
            if(!await store.VerifyInstalledAsync(ct).ConfigureAwait(false))
                throw new InvalidDataException("Offline Arabic package checksum verification failed.");
        }finally{gate.Release();}
    }

    private async Task<string> TranslateAsync(string source,CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try{
            ObjectDisposedException.ThrowIf(disposed,this);
            ct.ThrowIfCancellationRequested();
            if(engine is null){
                if(!await store.VerifyInstalledAsync(ct).ConfigureAwait(false))throw new TranslatorException(TranslatorStatus.NeedsDownload);
                try{
                    engine=await Task.Run(()=>new OnnxMarianEngine(store.InstallDirectory,128,beams:2,heads:8,headDimension:64),ct).ConfigureAwait(false);
                }catch(Exception ex) when(ex is not OperationCanceledException){throw new TranslatorException(TranslatorStatus.EngineFailed,ex);}
            }
            if(cache.TryGet(source,out var existing))return existing;
            string output;
            try{output=await Task.Run(()=>engine.Translate(source,ct),ct).ConfigureAwait(false);}
            catch(Exception ex) when(ex is not OperationCanceledException){throw new TranslatorException(TranslatorStatus.EngineFailed,ex);}
            ct.ThrowIfCancellationRequested();
            if(!ArabicOutputQuality.Accepts(source,output))throw new TranslatorException(TranslatorStatus.OutputRejected);
            cache.Store(source,output);return output;
        }finally{gate.Release();}
    }

    public void Dispose()
    {
        gate.Wait();
        try{if(disposed)return;disposed=true;engine?.Dispose();engine=null;}
        finally{gate.Release();}
    }
    private sealed class Translator(OfflineArabicModel owner):ITextTranslator
    {
        public Task<string> TranslateAsync(string text,CancellationToken cancellationToken=default)=>owner.TranslateAsync(text,cancellationToken);
    }
}
