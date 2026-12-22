// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.Core.Tests;
public class XboxNavigationTests
{
    [Theory]
    [InlineData("https://play.xbox.com/remoteplay",true)]
    [InlineData("https://login.live.com/oauth20_authorize.srf",true)]
    [InlineData("https://xbox.com.evil.example/",false)]
    [InlineData("https://evilxbox.com/",false)]
    [InlineData("http://login.live.com/",false)]
    [InlineData("file:///etc/passwd",false)]
    [InlineData("https://user@play.xbox.com/remoteplay",false)]
    [InlineData("https://play.xbox.com:444/remoteplay",false)]
    [InlineData("https://tenant.akamaized.net/",false)]
    [InlineData("https://tenant.msecnd.net/",false)]
    public void NavigationStaysInsideExactMicrosoftDomainBoundaries(string url,bool allowed)=>Assert.Equal(allowed,XboxNavigation.Allowed(url));
    [Theory]
    [InlineData("https://play.xbox.com/remoteplay",true)]
    [InlineData("https://login.live.com/login",false)]
    [InlineData("https://play.xbox.com:444/remoteplay",false)]
    [InlineData("https://user@play.xbox.com/remoteplay",false)]
    [InlineData("https://play.xbox.com.evil.example/remoteplay",false)]
    public void OnlyOfficialXboxPlayerCanEnableCapture(string url,bool allowed)=>Assert.Equal(allowed,XboxNavigation.Gameplay(url));
}
