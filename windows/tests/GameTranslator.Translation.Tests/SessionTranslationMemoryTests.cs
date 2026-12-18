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
        var local=new SuccessfulEngine();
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

    [Fact]
    public void OptionalPersonalMemoryLoadsLocallyWithoutChangingAnExistingEntry()
    {
        using var asset=typeof(SessionTranslationMemory).Assembly.GetManifestResourceStream("dex-private-memory.jsonl");
        var cache=new TranslationCache(targetLanguage:"ar");
        cache.Store("A sentence already saved.","جملة محفوظة مسبقًا.");
        SessionTranslationMemory.LoadPersonalMemory("GTA6",cache);
        if(asset is null)Assert.Equal(1,cache.Count);
        else
        {
            Assert.True(cache.Count>1);
            Assert.True(cache.TryGet("Give me that. I'll put you in front of a judge.",out _));
        }
        Assert.True(cache.TryGet("A sentence already saved.",out var saved));
        Assert.Equal("جملة محفوظة مسبقًا.",saved);
        int count=cache.Count;
        SessionTranslationMemory.LoadPersonalMemory("GTA6",cache);
        Assert.Equal(count,cache.Count);
    }

    [Fact]
    public async Task SuccessfulPrimaryTranslationSurvivesAReopenedLocalCache()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".jsonl");
        try
        {
            const string line="Close the window.";
            var primary=new SuccessfulEngine();
            var first=new SessionTranslationMemory(primary,new TranslationCache(path,targetLanguage:"ar"),[]);
            Assert.Equal("أغلق النافذة.",await first.TranslateAsync(line));
            Assert.Equal(1,primary.Calls);

            var nextPrimary=new FailingEngine();
            var reopened=new SessionTranslationMemory(nextPrimary,new TranslationCache(path,targetLanguage:"ar"),[]);
            Assert.Equal("أغلق النافذة.",await reopened.TranslateAsync(line));
            Assert.Equal(0,nextPrimary.Calls);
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

    private sealed class SuccessfulEngine:ITextTranslator
    {
        public int Calls {get;private set;}
        public Task<string> TranslateAsync(string text,CancellationToken token=default)
        {
            Calls++;
            return Task.FromResult("أغلق النافذة.");
        }
    }
}
