// SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GameTranslator.RemotePlay;

/// <summary>Yerel ağdaki PS5'leri bulur ve uyutulmuş olanı uyandırır.</summary>
public static class ConsoleDiscovery
{
    internal const string Broadcast = "255.255.255.255";

    /// <summary><paramref name="host"/> verilirse yalnız o adrese sorulur (genel yayın bazı ağlarda engellenebiliyor).
    /// İptal, beklemeyi bırakır; arka plandaki arama süresi dolunca kendiliğinden biter.</summary>
    public static Task<IReadOnlyList<ConsoleInfo>> DiscoverAsync(string? host = null, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var duration = timeout ?? TimeSpan.FromSeconds(3);
        // Arama süre boyunca uyuyarak bekler; iş havuzunu tutmamak için ayrı iş parçacığında çalışır.
        return Task.Factory.StartNew(() => Discover(host, duration), CancellationToken.None,
                                     TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(ct);
    }

    /// <summary>Only a unique recorded name match may change the remembered address.
    /// A lone, differently named console is not proof that the registered device moved.</summary>
    internal static ConsoleInfo? PickMoved(IReadOnlyList<ConsoleInfo> found, string name)
    {
        var named = found.Where(c => c.Name == name).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>Kayıtlı PS5'i dinlenme modundan uyandırır.</summary>
    public static void Wake(RegisteredConsole console)
    {
        var credential = console.WakeCredential ?? throw new InvalidOperationException("Registration key is not a wake credential");
        if (NativeMethods.IsAvailable)
        {
            try
            {
                NativeMethods.EnsureInitialized();
                NativeMethods.cs_wake(console.Host, credential);
            }
            catch { }
        }
    }

    private sealed class Collector
    {
        public readonly Dictionary<string, ConsoleInfo> Hosts = [];
    }

    /// <summary>Bloklayan arama (oturum kuyruğu ve DiscoverAsync kullanır).</summary>
    internal static unsafe IReadOnlyList<ConsoleInfo> Discover(string? host, TimeSpan timeout)
    {
        if (NativeMethods.IsAvailable)
        {
            try
            {
                NativeMethods.EnsureInitialized();
                var targets = host is null ? LocalTargets() : [host];
                var collector = new Collector();
                var handle = GCHandle.Alloc(collector);
                var strings = new nint[targets.Count];
                try
                {
                    for (var i = 0; i < targets.Count; i++) strings[i] = Marshal.StringToCoTaskMemUTF8(targets[i]);
                    delegate* unmanaged[Cdecl]<byte*, byte*, int, nint, void> callback = &OnConsole;
                    fixed (nint* pointer = strings)
                        NativeMethods.cs_discover(pointer, strings.Length, (int)timeout.TotalMilliseconds, (nint)callback, GCHandle.ToIntPtr(handle));
                }
                finally
                {
                    foreach (var pointer in strings) Marshal.FreeCoTaskMem(pointer);
                    handle.Free();
                }
                lock (collector)
                {
                    if (collector.Hosts.Count > 0)
                        return [.. collector.Hosts.Values.OrderBy(c => c.Host, StringComparer.Ordinal)];
                }
            }
            catch
            {
                // Sessizce managed sonuca düş
            }
        }

        // Managed UDP aramasını dene
        return DiscoverPureManaged(host, timeout);
    }

    internal static IReadOnlyList<ConsoleInfo> DiscoverPureManaged(string? host, TimeSpan timeout)
    {
        var found = new Dictionary<string, ConsoleInfo>();
        try
        {
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            udp.Client.ReceiveTimeout = Math.Max(500, (int)timeout.TotalMilliseconds);

            var payload = System.Text.Encoding.UTF8.GetBytes("SRCH * HTTP/1.1\r\ndevice-discovery-protocol-version:00030010\r\n\r\n");
            
            var targets = host is null ? LocalTargets() : [host];
            foreach (var target in targets)
            {
                if (IPAddress.TryParse(target, out var targetIp))
                {
                    try { udp.Send(payload, payload.Length, new IPEndPoint(targetIp, 9302)); } catch { }
                }
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                try
                {
                    var remoteEp = new IPEndPoint(IPAddress.Any, 0);
                    var bytes = udp.Receive(ref remoteEp);
                    var text = System.Text.Encoding.UTF8.GetString(bytes);
                    if(ParseManagedResponse(remoteEp.Address.ToString(),text) is {} item)
                        found[item.Host]=item;
                }
                catch (SocketException)
                {
                    break;
                }
                catch
                {
                    // Diğer hatalarda döngüyü kesme
                }
            }
        }
        catch
        {
            // Soket açma hatası
        }
        return [.. found.Values.OrderBy(c => c.Host, StringComparer.Ordinal)];
    }

    public static bool IsPrivateIpv4(string host)
    {
        if(host.Split('.').Length!=4||!IPAddress.TryParse(host,out var ip)||
            ip.AddressFamily!=AddressFamily.InterNetwork||ip.ToString()!=host)return false;
        var b=ip.GetAddressBytes();
        return b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1] is >=16 and <=31;
    }

    // PS5 DDP sends 200 when awake and 620 during rest mode; "status-code"
    // is not required. Unrelated UDP messages must not become console candidates.
    internal static ConsoleInfo? ParseManagedResponse(string host,string response)
    {
        if(!IsPrivateIpv4(host))return null;
        var lines=response.Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries);
        if(lines.Length==0)return null;
        bool awake=lines[0].StartsWith("HTTP/1.1 200 ",StringComparison.OrdinalIgnoreCase);
        bool standby=lines[0].StartsWith("HTTP/1.1 620 ",StringComparison.OrdinalIgnoreCase);
        if(!awake&&!standby)return null;
        string? name=null,type=null,protocol=null;
        foreach(var line in lines.Skip(1)){
            int split=line.IndexOf(':');if(split<=0)continue;
            var key=line[..split].Trim();var value=line[(split+1)..].Trim();
            if(key.Equals("host-name",StringComparison.OrdinalIgnoreCase))name=value;
            if(key.Equals("host-type",StringComparison.OrdinalIgnoreCase))type=value;
            if(key.Equals("device-discovery-protocol-version",StringComparison.OrdinalIgnoreCase))protocol=value;
            if(key.Equals("status-code",StringComparison.OrdinalIgnoreCase)&&value.Equals("standby",StringComparison.OrdinalIgnoreCase))standby=true;
        }
        if(type is not null&&!type.Equals("PS5",StringComparison.OrdinalIgnoreCase))return null;
        if(protocol is not null&&protocol!="00030010")return null;
        if(string.IsNullOrWhiteSpace(name))return null;
        return new(host,name,!standby);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnConsole(byte* host, byte* name, int awake, nint user)
    {
        try
        {
            if (GCHandle.FromIntPtr(user).Target is not Collector collector || NativeMethods.Utf8(host) is not { } address) return;
            var info = new ConsoleInfo(address, NativeMethods.Utf8(name) ?? "PS5", awake != 0);
            lock (collector) collector.Hosts[info.Host] = info;
        }
        catch
        {
            // Yerel iş parçacığına istisna sızmamalı.
        }
    }

    /// <summary>Bağlı IPv4 ağlarındaki tüm adresler (en çok /22, yani 1022 adres) ve genel yayın.</summary>
    internal static IReadOnlyList<string> LocalTargets()
    {
        var result = new List<string>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var unicast in adapter.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(unicast.Address)) continue;
                    var mask = unicast.IPv4Mask;
                    if (mask is null || mask.Equals(IPAddress.Any)) continue;
                    result.AddRange(Hosts(ToUInt32(unicast.Address), ToUInt32(mask)).Select(ToText));
                }
            }
        }
        catch (NetworkInformationException)
        {
            // Ağ bilgisi okunamazsa yalnız genel yayın kalır.
        }
        result.Add(Broadcast);
        return [.. result.Distinct()];
    }

    /// <summary>Ağdaki diğer adresler (ağ ve yayın adresi hariç); /22'den büyük ağlarda boş.</summary>
    internal static IReadOnlyList<uint> Hosts(uint address, uint netmask)
    {
        var hostCount = ~netmask;
        if (hostCount <= 1 || hostCount > 1023) return [];
        var network = address & netmask;
        var result = new List<uint>((int)hostCount);
        for (uint i = 1; i < hostCount; i++)
            if (network + i != address) result.Add(network + i);
        return result;
    }

    internal static uint ToUInt32(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    internal static string ToText(uint address) => $"{address >> 24}.{(address >> 16) & 0xFF}.{(address >> 8) & 0xFF}.{address & 0xFF}";
}
