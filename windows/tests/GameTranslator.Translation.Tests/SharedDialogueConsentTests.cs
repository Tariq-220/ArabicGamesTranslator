// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
using Xunit;

namespace GameTranslator.Translation.Tests;

public sealed class SharedDialogueConsentTests : IDisposable
{
    private readonly string folder=Path.Combine(Path.GetTempPath(),"dex-community-test-"+Guid.NewGuid().ToString("N"));
    private const string Game="GTA 6",Source="Head for the plane.",Arabic="توجّه إلى الطائرة.";
    private const string Secret="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    public SharedDialogueConsentTests()=>Directory.CreateDirectory(folder);
    public void Dispose()=>Directory.Delete(folder,true);
    [Fact]
    public async Task StoredCredentialAloneDoesNotEnableContribution()
    {
        int calls=0;
        var memory=new SharedDialogueMemory(folder,()=>Secret,verifiedPendingSubmit:(_,_,_)=>{calls++;return Task.FromResult(true);});
        memory.BeginSession();memory.Offer(Game,Source,Arabic);await memory.EndSessionAsync();
        Assert.False(memory.Enabled);Assert.Equal(0,calls);Assert.Equal(0,memory.PendingCount);
        Assert.Empty(Directory.GetFiles(folder));
    }
    [Fact]
    public async Task OptInCollectsOnlyAtSessionEndAndRetainsUnacknowledgedBatchesAcrossRestart()
    {
        int calls=0;
        var memory=new SharedDialogueMemory(folder,()=>Secret,true,(batch,credential,_)=>{
            calls++;Assert.Equal(Secret,credential);var pair=Assert.Single(batch);
            Assert.Equal(new SharedDialogueMemory.Pair("gta6",Source,Arabic),pair);
            return Task.FromResult(false);
        });
        memory.BeginSession();
        memory.Offer(Game,"  Head for\t the plane.  ",Arabic);
        memory.Offer(Game,Source,Arabic);
        memory.Offer(Game,"My email is person@example.com","بريدي الإلكتروني.");
        memory.Offer("unknown",Source,Arabic);
        await memory.RetryAsync();
        Assert.Equal(0,calls);Assert.Equal(0,memory.PendingCount);
        await memory.EndSessionAsync();
        Assert.Equal(1,calls);Assert.Equal(1,memory.PendingCount);
        Assert.Single(Directory.GetFiles(folder));
        var restored=new SharedDialogueMemory(folder,()=>Secret,true,(batch,_,_)=>{
            calls++;Assert.Single(batch);return Task.FromResult(true);
        });
        Assert.Equal(1,restored.PendingCount);
        await restored.RetryAsync();
        Assert.Equal(2,calls);Assert.Equal(0,restored.PendingCount);
        Assert.Empty(Directory.GetFiles(folder));
    }
    [Fact]
    public async Task UnverifiedProductionEndpointQueuesLocallyAndRevocationDeletesPending()
    {
        var memory=new SharedDialogueMemory(folder,()=>Secret,true);
        memory.BeginSession();memory.Offer(Game,Source,Arabic);await memory.EndSessionAsync();
        Assert.False(memory.CanSubmit);Assert.Equal(1,memory.PendingCount);
        Assert.Contains("خادم مراجعة",memory.Status);
        memory.SetConsent(false);
        Assert.False(memory.Enabled);Assert.Equal(0,memory.PendingCount);
        Assert.Empty(Directory.GetFiles(folder));
        memory.SetConsent(true);
        memory.Offer(Game,Source,Arabic);await memory.EndSessionAsync();
        Assert.Equal(0,memory.PendingCount); // no session started since new consent
    }
    [Fact]
    public async Task OptOutCancelsInFlightAndNeverSendsAnotherBatch()
    {
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cancelled=false;int calls=0;
        var memory=new SharedDialogueMemory(folder,()=>Secret,true,async(_,_,ct)=>{
            calls++;started.SetResult();
            try{await Task.Delay(Timeout.Infinite,ct);}catch(OperationCanceledException){cancelled=true;throw;}
            return true;
        });
        memory.BeginSession();memory.Offer(Game,Source,Arabic);
        var work=memory.EndSessionAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));memory.SetConsent(false);
        await work.WaitAsync(TimeSpan.FromSeconds(2));
        await memory.RetryAsync();
        Assert.True(cancelled);Assert.Equal(1,calls);Assert.Equal(0,memory.PendingCount);
    }
    [Fact]
    public void RejectsCredentialsLinksPhoneNumbersAndUnknownGames()
    {
        Assert.NotNull(SharedDialogueMemory.Candidate(Game,Source,Arabic));
        foreach(var text in new[]{"Call 0551234567 now.","https://example.com","api key please","Send to user@example.com","token is ghp_abcdefghijklmnop","12ab3456-1234-1234-1234-123456789abc:fx"})
            Assert.Null(SharedDialogueMemory.Candidate(Game,text,Arabic));
        Assert.Null(SharedDialogueMemory.Candidate("Other Game",Source,Arabic));
        Assert.Null(SharedDialogueMemory.Candidate(Game,Source,"Not translated"));
    }
    [Fact]
    public async Task AbortedSessionIsNeverQueuedAndQueueHasBoundedSize()
    {
        var memory=new SharedDialogueMemory(folder,()=>Secret,true);
        memory.BeginSession();memory.Offer(Game,Source,Arabic);memory.AbortSession();
        await memory.EndSessionAsync();Assert.Equal(0,memory.PendingCount);
        memory.BeginSession();
        for(int n=0;n<SharedDialogueMemory.MaxPending+10;n++)
            memory.Offer(Game,"Head for the plane. "+n,"توجّه إلى الطائرة. "+n);
        await memory.EndSessionAsync();
        Assert.Equal(SharedDialogueMemory.MaxPending,memory.PendingCount);
        Assert.Contains("ممتلئة",memory.Status);
    }
    private sealed class Engine:ITextTranslator
    {
        public Task<string> TranslateAsync(string text,CancellationToken cancellationToken=default)=>Task.FromResult(Arabic);
    }
    [Fact]
    public async Task SuccessfulEngineResultIsNotContributedUntilShownAndCannotBeRepeated()
    {
        uniqueContributions=0;
        var memory=new SessionTranslationMemory(new Engine(),new TranslationCache(targetLanguage:"ar"),[],contribute:(_,_)=>uniqueContributions++);
        await memory.TranslateAsync(Source);
        Assert.Equal(0,uniqueContributions);
        memory.AcceptShownDialogue("Different line.",Arabic);
        Assert.Equal(0,uniqueContributions);
        memory.AcceptShownDialogue(Source,Arabic);
        memory.AcceptShownDialogue(Source,Arabic);
        Assert.Equal(1,uniqueContributions);
    }
    private int uniqueContributions;
}
