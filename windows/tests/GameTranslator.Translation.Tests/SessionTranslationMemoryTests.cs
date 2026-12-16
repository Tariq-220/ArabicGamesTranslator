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
