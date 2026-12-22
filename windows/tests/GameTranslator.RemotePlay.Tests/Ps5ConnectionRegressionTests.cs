// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
namespace GameTranslator.RemotePlay.Tests;

public class Ps5ConnectionRegressionTests
{
    [Theory][InlineData("200 OK",true)][InlineData("620 Server Standby",false)]
    public void ManagedDiscoveryRecognizesWakeAndStandby(string status,bool awake)
    {
        var result=ConsoleDiscovery.ParseManagedResponse("192.168.1.25",$"HTTP/1.1 {status}\r\nhost-name: MyPS5\r\nhost-type: PS5\r\ndevice-discovery-protocol-version:00030010\r\n");
        Assert.Equal(new ConsoleInfo("192.168.1.25","MyPS5",awake),result);
    }
    [Theory][InlineData("HTTP/1.1 200 OK\r\nhost-name:PS4\r\nhost-type:PS4\r\n")]
    [InlineData("host-name: random")]
    [InlineData("HTTP/1.1 200 OK\r\nhost-name:PS5\r\ndevice-discovery-protocol-version:00020020\r\n")]
    public void DiscoveryIgnoresUnrelatedResponses(string response)=>Assert.Null(ConsoleDiscovery.ParseManagedResponse("192.168.1.25",response));
    [Theory][InlineData("192.168.1.25",true)][InlineData("10.240.187.130",true)][InlineData("172.31.1.1",true)]
    [InlineData("172.32.1.1",false)][InlineData("127.0.0.1",false)][InlineData("8.8.8.8",false)][InlineData("192.168.1",false)]
    public void ManualHostAcceptsOnlyLocalIpv4(string address,bool expected)=>Assert.Equal(expected,ConsoleDiscovery.IsPrivateIpv4(address));
    [Theory][InlineData("PS5 kaydı başlıyor: 192.168.1.25, hesap kimliği secret-value")]
    [InlineData("ps5-register başlatılıyor: 192.168.1.25, PIN: secret-value")]
    [InlineData("معرّف الحساب secret-value")][InlineData("رمز الاقتران secret-value")]
    [InlineData("RP-RegistKey secret-value")]
    public void DiagnosticsNeverKeepCredentialsAcrossLanguages(string text)=>Assert.DoesNotContain("secret-value",RemotePlayLog.SafeDiagnostic(text));

    [Fact]
    public async Task SupersededNativeFrameCannotEnterRenderer()
    {
        int received=0;var accepted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var delivery=new FrameDelivery(frame=>{Interlocked.Increment(ref received);accepted.TrySetResult();});
        Offer(delivery,()=>false);
        // A frame may become invalid even after it was copied; the last check is immediately before delivery.
        int checks=0;Offer(delivery,()=>Interlocked.Increment(ref checks)<3);
        await Task.Delay(100);
        Assert.Equal(0,Volatile.Read(ref received));
        Offer(delivery,()=>true);
        await accepted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(1,Volatile.Read(ref received));
    }
    private static unsafe void Offer(FrameDelivery delivery,Func<bool> valid)
    {
        byte[] pixels=[1,2,3,4];
        fixed(byte* pointer=pixels)delivery.Offer((nint)pointer,1,1,4,valid);
    }
}
