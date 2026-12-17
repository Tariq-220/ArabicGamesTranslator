// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
using GameTranslator.Translation;

public sealed class SessionMemoryDeepLTranslatorTests
{
    [Fact]
    public async Task UsesExistingHistoryAndRemembersFallbackBeforeTryingEitherEngineAgain()
    {
        var previous=new TranslationCache();
        previous.Store("Open the door.","افتح الباب.");
        var primary=new FailingEngine();
        var local=new LocalEngine();
        var memory=new SessionTranslationMemory(primary,new TranslationCache(),[previous],local);
        Assert.Equal("افتح الباب.",await memory.TranslateAsync("Open the door."));
        Assert.Equal(0,primary.Calls);
        Assert.Equal("أغلق النافذة.",await memory.TranslateAsync("Close the window."));
        Assert.Equal("أغلق النافذة.",await memory.TranslateAsync("Close the window."));
        Assert.Equal(1,primary.Calls);
        Assert.Equal(1,local.Calls);
    }

    [Fact]
    public void ImportsSuccessfulAndroidDialogueForTheSelectedGameWithoutDiagnostics()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".jsonl");
        try
        {
            File.WriteAllLines(path,[
                """{"id":1,"mode":"subtitles","engine":"DeepL","game":"Grand Theft Auto VI","source":"Open the door.","arabic":"افتح الباب."}""",
                """{"id":2,"mode":"subtitles","engine":"DeepL","game":"Grand Theft Auto VI","source":"Close the door.","arabic":"أغلق الباب.","rating":-1}""",
                """{"id":3,"mode":"subtitles","engine":"DeepL","game":"Red Dead Redemption 2","source":"Bring the horse.","arabic":"أحضر الحصان."}""",
                """{"type":"session-metrics","source":"Run now.","arabic":"اركض الآن."}"""
            ]);
            var cache=new TranslationCache(targetLanguage:"ar");
            Assert.Equal(1,SessionTranslationMemory.ImportDialogueHistory(path,"GTA6",cache));
            Assert.True(cache.TryGet("Open the door.",out var translation));
            Assert.Equal("افتح الباب.",translation);
            Assert.False(cache.TryGet("Close the door.",out _));
            Assert.False(cache.TryGet("Bring the horse.",out _));
            Assert.Equal(0,SessionTranslationMemory.ImportDialogueHistory(path,"GTA6",cache));
        }
        finally{File.Delete(path);}
    }

    private sealed class FailingEngine:ITextTranslator
    {
        public int Calls {get;private set;}
        public Task<string> TranslateAsync(string text,CancellationToken token=default)
        {
            Calls++;
            return Task.FromException<string>(new TranslatorException(TranslatorStatus.QuotaExceeded));
        }
    }

    private sealed class LocalEngine:ITextTranslator
    {
        public int Calls {get;private set;}
        public Task<string> TranslateAsync(string text,CancellationToken token=default)
        {
            Calls++;
            return Task.FromResult("أغلق النافذة.");
        }
    }
}
