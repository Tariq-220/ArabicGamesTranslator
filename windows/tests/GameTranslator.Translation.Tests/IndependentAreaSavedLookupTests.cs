// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
using GameTranslator.Translation;

public sealed class IndependentAreaSavedLookupTests
{
    sealed class Engine:ITextTranslator
    {
        public int Calls;
        public Task<string> TranslateAsync(string text,CancellationToken token=default)
        {Calls++;return Task.FromResult("اذهب إلى الطائرة.");}
    }

    [Fact]
    public async Task IndependentExactCacheCanBeReadWithoutProviderOrDialogueFallback()
    {
        const string source="Head for the plane.";
        var dialogue=new TranslationCache(targetLanguage:"ar");
        dialogue.Store(source,"توجّه إلى الطائرة.");
        var engine=new Engine();
        var memory=new SessionTranslationMemory(engine,dialogue,[]);
        Assert.Null(memory.ReadSavedIndependentArea("RDR2",source));
        var area=memory.ForIndependentArea();
        Assert.Equal("اذهب إلى الطائرة.",await area.TranslateAsync(source));
        Assert.Contains("الطائرة",memory.ReadSavedIndependentArea("RDR2",source)!);
        Assert.Null(memory.ReadSavedIndependentArea("RDR2","Head for the plane?"));
        Assert.Null(memory.ReadSavedIndependentArea("RDR2",StyledAreaText.Encode([new(source)])));
        Assert.Equal(1,engine.Calls);
        Assert.Equal("توجّه إلى الطائرة.",await memory.TranslateAsync(source));
        Assert.Equal(1,engine.Calls);
    }
}
