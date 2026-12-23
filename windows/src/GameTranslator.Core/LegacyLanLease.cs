// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
namespace GameTranslator.Core;

/// <summary>Explicit, temporary compatibility for one chosen home-LAN display.
/// It is NOT device authentication or encryption. Never infer consent from saved addresses,
/// discovery, v1 PIN results, a failed v2 connection, or an HTTP request.</summary>
internal sealed class LegacyLanLease(Func<long>? clock = null)
{
    private readonly object gate = new();
    private readonly Func<long> now = clock ?? (() => Environment.TickCount64);
    private IPAddress? address;
    private long until;
    internal const long DurationMs = 30 * 60 * 1000;
    internal static IPAddress Normalize(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
    internal static bool IsLoopback(IPAddress ip) => IPAddress.IsLoopback(Normalize(ip));
    internal static bool TryPrivateIPv4(string input, out IPAddress? peer)
    {
        peer = null;
        if (!IPAddress.TryParse(input, out var parsed) || parsed.ToString() != input ||
            parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var b = parsed.GetAddressBytes();
        if (!(b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168)) return false;
        peer = parsed;
        return true;
    }
    internal bool Grant(string exactPeer)
    {
        if (!TryPrivateIPv4(exactPeer, out var peer)) return false;
        lock (gate) { address = peer; until = now() + DurationMs; }
        return true;
    }
    internal void RetainOnly(string exactPeer)
    {
        lock (gate)
        {
            if (!TryPrivateIPv4(exactPeer, out var peer) || address == null || !address.Equals(peer)) { address = null; until = 0; }
        }
    }
    internal void Revoke() { lock (gate) { address = null; until = 0; } }
    internal bool Allows(IPAddress ip)
    {
        if (IsLoopback(ip)) return true;
        lock (gate)
        {
            if (now() >= until) { address = null; return false; }
            return address != null && address.Equals(Normalize(ip));
        }
    }
    internal bool AllowsRequest(IPAddress ip, string headers, string method, string target)
    {
        if (!LocalRequestPolicy.Allows(ip, headers) || method is not ("GET" or "POST" or "OPTIONS")) return false;
        if (!target.StartsWith('/') || target.StartsWith("//") || target.Contains('#') || target.Contains('\\')) return false;
        // Discovery returns no translation/pairing secret and never grants access.
        if (method == "GET" && target == "/hello") return true;
        if (!Allows(ip)) return false;
        // OBS is local-only. An approved legacy TV cannot register as a viewer.
        if (!IsLoopback(ip) && (target.Split('?')[0] == "/obs" || target.Contains("viewer=obs", StringComparison.Ordinal))) return false;
        // Browser origin from another LAN page is not authorization. Native clients send
        // no Origin; a temporarily approved packaged TV may use an opaque file origin.
        string? host = null, origin = null;
        foreach (var line in headers.Split("\r\n").Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 1) return false;
            var name = line[..colon]; var value = line[(colon + 1)..].Trim();
            if (name != name.Trim()) return false;
            if (name.Equals("Host", StringComparison.OrdinalIgnoreCase)) host = value;
            if (name.Equals("Origin", StringComparison.OrdinalIgnoreCase)) origin = value;
            if (name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)) return false;
            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && value != "0") return false;
        }
        if (origin == null) return true;
        if (origin is "null" or "file://") return !IsLoopback(ip);
        return Uri.TryCreate("http://" + host, UriKind.Absolute, out var expected)
            && Uri.TryCreate(origin, UriKind.Absolute, out var actual)
            && actual.Scheme == "http" && actual.UserInfo.Length == 0
            && actual.AbsolutePath == "/" && actual.Query.Length == 0 && actual.Fragment.Length == 0
            && actual.Host.Equals(expected.Host, StringComparison.OrdinalIgnoreCase) && actual.Port == expected.Port;
    }
}
