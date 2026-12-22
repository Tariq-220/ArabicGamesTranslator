// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core.LgTv;
using GameTranslator.RemotePlay;
using GameTranslator.Shell;

namespace GameTranslator.Shell.Tests;

public class WebOsCodePairingTests
{
    [Fact]
    public void OldSavedLgConnectionRetainsLegacyPairingAndNewCodeConnectionRoundTrips()
    {
        var old=System.Text.Json.JsonSerializer.Deserialize<LgTv>("{\"Name\":\"LG TV\",\"Host\":\"192.168.1.10\",\"Brand\":0}");
        Assert.NotNull(old);
        Assert.False(old!.CodePaired);
        var current=old with {CodePaired=true};
        Assert.Equal(current,System.Text.Json.JsonSerializer.Deserialize<LgTv>(System.Text.Json.JsonSerializer.Serialize(current)));
    }

    [Fact]
    public async Task SavedWebOsCodePairDoesNotReopenSsApKeeperOrDevModeRefresh()
    {
        var store=new MemoryStore();
        store.Save(StoreKeys.AccountId,Enumerable.Repeat((byte)1,8).ToArray());
        store.Save(StoreKeys.Console,new RegisteredConsole("192.168.1.253","PS5",
            Enumerable.Repeat((byte)0x31,16).ToArray(),Enumerable.Repeat((byte)2,16).ToArray()));
        var target=new LgTv("LG webOS","127.0.0.1",TvBrand.Lg,CodePaired:true);
        store.Save(StoreKeys.Tv,target);
        var services=new FakeServices();
        using var controller=AppControllerTests.Make(services,store);
        await controller.ListenForSavedScreenAsync();
        await controller.StartAsync();
        Assert.Equal(target,controller.Tv);
        Assert.True(controller.IsRunning);
        Assert.Empty(services.Keepers);
    }
}
