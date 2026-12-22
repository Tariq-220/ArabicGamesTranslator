// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
using GameTranslator.RemotePlay;
using GameTranslator.Shell;

namespace GameTranslator.Shell.Tests;
public class Ps5SetupRegressionTests
{
    private static Uri Redirect=>new("https://remoteplay.dl.playstation.net/remoteplay/redirect?code=fixture");
    [Fact]
    public async Task NewAccountInvalidatesOldPairingButSameAccountKeepsIt()
    {
        var services=new FakeServices();var store=new MemoryStore();
        using var controller=AppControllerTests.Make(services,store);
        await controller.CompletePsnLoginAsync(Redirect);
        await controller.RegisterAsync("192.168.1.253","١٢٣٤ ٥٦٧٨");
        var saved=controller.Console;
        Assert.NotNull(saved);
        await controller.CompletePsnLoginAsync(Redirect);
        Assert.Equal(saved,controller.Console);
        services.LoginAccountId=Enumerable.Repeat((byte)2,8).ToArray();
        await controller.CompletePsnLoginAsync(Redirect);
        Assert.Null(controller.Console);
        Assert.Null(store.Load<RegisteredConsole>(StoreKeys.Console));
        Assert.Equal(services.LoginAccountId,controller.AccountId);
        await controller.RegisterAsync("192.168.1.253","01234567");
        Assert.NotNull(controller.Console);
    }

    [Fact]
    public async Task ForgetPlayStationRemovesOnlyAccountAndConsole()
    {
        var services=new FakeServices();var store=new MemoryStore();
        store.Save(StoreKeys.TvKey,"test-tv-key");
        using var controller=AppControllerTests.Make(services,store);
        await controller.CompletePsnLoginAsync(Redirect);
        await controller.RegisterAsync("192.168.1.253","12345678");
        controller.ForgetPlayStation();
        Assert.Null(controller.AccountId);Assert.Null(controller.Console);
        Assert.Null(store.Load<byte[]>(StoreKeys.AccountId));
        Assert.Null(store.Load<RegisteredConsole>(StoreKeys.Console));
        Assert.Equal("test-tv-key",store.Load<string>(StoreKeys.TvKey));
    }

    [Fact]
    public async Task ForgetDuringLoginCannotRestoreOldIdentity()
    {
        var services=new FakeServices();var store=new MemoryStore();
        var completion=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        services.LoginOverride=()=>completion.Task;
        using var controller=AppControllerTests.Make(services,store);
        var pending=controller.CompletePsnLoginAsync(Redirect);
        controller.ForgetPlayStation();
        completion.SetResult(Enumerable.Repeat((byte)3,8).ToArray());
        await Assert.ThrowsAsync<OperationCanceledException>(()=>pending);
        Assert.Null(controller.AccountId);Assert.Null(store.Load<byte[]>(StoreKeys.AccountId));
    }

    [Fact]
    public async Task AuthErrorDoesNotCarryRawProviderDetail()
    {
        var services=new FakeServices();services.LoginOverride=()=>Task.FromException<byte[]>(new PsnAccountException(PsnLoginFailure.Refused,403,"fixture-sensitive-value"));
        using var controller=AppControllerTests.Make(services);
        var error=await Assert.ThrowsAsync<PsnAccountException>(()=>controller.CompletePsnLoginAsync(Redirect));
        Assert.Equal(403,error.StatusCode);Assert.Null(error.Detail);Assert.DoesNotContain("fixture-sensitive-value",error.ToString());
    }

    [Fact]
    public async Task WrongCodeAndMixedTextCannotMasqueradeAsValidPin()
    {
        var services=new FakeServices();using var controller=AppControllerTests.Make(services);
        await controller.CompletePsnLoginAsync(Redirect);
        var malformed=await Assert.ThrowsAsync<AppException>(()=>controller.RegisterAsync("192.168.1.253","a12345678"));
        Assert.Equal(AppError.InvalidPin,malformed.Error);Assert.Null(services.Registered);
        services.RegisterError=new RegistrationException(RegistrationFailure.WrongCode,0x80108b09);
        var invalid=await Assert.ThrowsAsync<AppException>(()=>controller.RegisterAsync("192.168.1.253","12345678"));
        Assert.Equal(AppError.InvalidPin,invalid.Error);
    }

    [Fact]
    public async Task ReplacedAndStoppedNativePreviewCannotPublishFramesOrState()
    {
        var services=new FakeServices();using var controller=AppControllerTests.Make(services);
        controller.Settings=controller.Settings with{VideoSource=VideoSourceType.RemotePlay};
        await controller.CompletePsnLoginAsync(Redirect);
        await controller.RegisterAsync("192.168.1.253","12345678");
        var observed=new List<Frame>();controller.VideoFrameObserved+=observed.Add;
        controller.StartSourcePreview();var old=services.Streams.Single();var frame=Frame.Blank(2,2);
        old.Emit(SessionState.Streaming);old.Emit(frame);Assert.Single(observed);
        controller.StartSourcePreview();var current=services.Streams.Last();
        current.Emit(SessionState.Streaming);old.Emit(SessionState.Disconnected(DisconnectKind.Network));old.Emit(frame);
        Assert.Equal(SessionState.Streaming,controller.SessionState);Assert.Single(observed);
        var fresh=Frame.Blank(3,3);current.Emit(fresh);Assert.Equal(2,observed.Count);Assert.Same(fresh,controller.LastFrame);
        controller.SystemResumed();Assert.Equal(1,current.Reconnects);
        controller.StopSourcePreview();current.Emit(frame);
        Assert.Equal(2,observed.Count);Assert.Null(controller.LastFrame);
    }
}
