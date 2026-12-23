// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
namespace GameTranslator.Core;

/// <summary>Separate native-only secure LAN listener. Never dispatches V1 HTTP paths.
/// A fresh TLS identity is used each start; re-enrollment is required after restart.
/// Windows Schannel needs a temporary OS-backed current-user key container; it is
/// not a persisted identity, not added to the trust store, and never written as a PFX file.
/// The local UI must display the exact certificate pin and one-time secret out of band.
/// The caller must never put enrollment material into a URL, clipboard history or diagnostic log.</summary>
public sealed class SecureLanServer : IDisposable
{
    private const int MaxConnections=24,MaxHeader=8192,MaxSpeech=8*1024*1024;
    private const long EnrollmentMs=2*60*1000;
    private readonly object gate=new();
    private readonly IPAddress localIp;
    private readonly X509Certificate2 certificate;
    private readonly ECDsa signingKey;
    private readonly string? windowsKeyName;
    private readonly CngProvider? windowsKeyProvider;
    public bool CleanupSucceeded {get;private set;}=true;
    private readonly TcpListener listener;
    private readonly Timer sweep;
    private readonly Func<string> snapshot;
    private readonly LanV2Sessions sessions=new();
    private readonly Dictionary<string,Pending> pending=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> peerIds=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Live> live=new(StringComparer.Ordinal);
    private readonly HashSet<TcpClient> connections=new();
    private readonly Dictionary<TcpClient,string> activeTransfers=new();
    private readonly Dictionary<string,byte[]> audio=new(StringComparer.Ordinal);
    private readonly Queue<string> audioOrder=new();
    private bool disposed;
    private int connected;
    private string? lastPeer;
    public int ConnectedPeers=>Volatile.Read(ref connected);
    public string? LastPeerAddress=>Volatile.Read(ref lastPeer);
    public event Action? Changed;
    internal Action<string>? TransportDiagnostic {get;set;} // safe type/HResult; tests only, no raw request/secret
    private void UpdateConnectedLocked()
    {
        Volatile.Write(ref connected,live.Count);
        Volatile.Write(ref lastPeer,live.Values.LastOrDefault()?.Peer);
        // Do not invoke the caller while holding the transport lock.
        _=Task.Run(()=>Changed?.Invoke());
    }
    public string LocalAddress=>localIp.ToString();
    public static bool IsPrivatePeerAddress(string? input)=>input is not null&&LegacyLanLease.TryPrivateIPv4(input,out _);
    public int Port {get;}
    public string CertificateSha256 {get;}
    private sealed record Pending(string Device, byte[] Token, long Until);
    private sealed record Request(string Method,string Path,Dictionary<string,string> Headers)
    {
        internal string? Header(string name)=>Headers.GetValueOrDefault(name);
    }
    private sealed class Live(TcpClient tcp,string peer)
    {
        internal TcpClient Tcp {get;}=tcp;
        internal string Peer {get;}=peer;
        internal Channel<string> Queue {get;}=Channel.CreateBounded<string>(new BoundedChannelOptions(32){SingleReader=true,FullMode=BoundedChannelFullMode.Wait});
        internal void Close(){Queue.Writer.TryComplete();Tcp.Dispose();}
    }
    public sealed class EnrollmentOffer : IDisposable
    {
        private readonly byte[] token;
        public string Address {get;}
        public int Port {get;}
        public string CertificateSha256 {get;}
        public string DeviceId {get;}
        internal EnrollmentOffer(string address,int port,string pin,string device,byte[] token)
            {Address=address;Port=port;CertificateSha256=pin;DeviceId=device;this.token=(byte[])token.Clone();}
        public byte[] CopyEnrollmentToken()=>(byte[])token.Clone();
        /// <summary>Only display locally while OCR is stopped. Not a URL or persistent credential.</summary>
        public string EncodeLocalCode()
        {
            byte[] bytes=new byte[86];
            try
            {
                IPAddress.Parse(Address).GetAddressBytes().CopyTo(bytes,0);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4,2),(ushort)Port);
                Convert.FromHexString(CertificateSha256).CopyTo(bytes,6);
                Convert.FromHexString(DeviceId).CopyTo(bytes,38);
                token.CopyTo(bytes,54);
                return "DEX2-"+Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
            }
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        public void Dispose()=>CryptographicOperations.ZeroMemory(token);
        public override string ToString()=>"Dex LAN secure enrollment [redacted]";
    }
    public SecureLanServer(string exactLocalAddress,Func<string> snapshot)
    {
        if(!LegacyLanLease.TryPrivateIPv4(exactLocalAddress,out var ip))throw new ArgumentException("A private IPv4 interface is required.");
        localIp=ip!;this.snapshot=snapshot??throw new ArgumentNullException(nameof(snapshot));
        signingKey=ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request=new CertificateRequest($"CN={localIp}",signingKey,HashAlgorithmName.SHA256);
        var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(localIp);request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},true));
        var generated=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddHours(25));
        if(OperatingSystem.IsWindows())
        {
            // Schannel's TLS handshake occurs outside our process and cannot use an
            // ephemeral CNG certificate private key. Import into the current-user
            // OS key container WITHOUT PersistKeySet/MachineKeySet/Exportable.
            // Only an encrypted PFX byte array exists transiently in memory; disposing
            // the imported certificate releases this temporary key. No cert trust install.
            byte[] secret=RandomNumberGenerator.GetBytes(32);byte[]? pfx=null;
            try
            {
                string password=Convert.ToBase64String(secret);
                pfx=generated.Export(X509ContentType.Pkcs12,password);
                certificate=X509CertificateLoader.LoadPkcs12(pfx,password,X509KeyStorageFlags.UserKeySet);
                if(!certificate.HasPrivateKey||!certificate.RawData.AsSpan().SequenceEqual(generated.RawData))
                {certificate.Dispose();throw new CryptographicException("Temporary TLS key import changed identity.");}
                using var imported=certificate.GetECDsaPrivateKey();
                if(imported is not ECDsaCng cng||cng.Key.IsEphemeral||cng.Key.IsMachineKey||string.IsNullOrEmpty(cng.Key.KeyName))
                {certificate.Dispose();throw new CryptographicException("Expected isolated temporary current-user TLS key.");}
                windowsKeyName=cng.Key.KeyName;windowsKeyProvider=cng.Key.Provider;
            }
            catch{signingKey.Dispose();throw;}
            finally
            {
                generated.Dispose();CryptographicOperations.ZeroMemory(secret);
                if(pfx is not null)CryptographicOperations.ZeroMemory(pfx);
            }
        }
        else certificate=generated;
        CertificateSha256=Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
        listener=new TcpListener(localIp,0);
        listener.Server.ExclusiveAddressUse=true;
        try{listener.Start();}catch{certificate.Dispose();DeleteOwnedWindowsKey();signingKey.Dispose();throw;}
        Port=((IPEndPoint)listener.LocalEndpoint).Port;
        sweep=new Timer(_=>Sweep(),null,1000,1000);
        _=AcceptLoop();
    }
    /// <summary>Local-only approval action for a chosen display. The secret must travel
    /// via a physical/out-of-band channel, not network discovery. No remote request calls this.</summary>
    public EnrollmentOffer PrepareLocallyApprovedEnrollment(string selectedPeer)
    {
        if(!LegacyLanLease.TryPrivateIPv4(selectedPeer,out _))throw new ArgumentException("A selected private IPv4 peer is required.");
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            PrunePending();
            if(pending.Remove(selectedPeer,out var previous))CryptographicOperations.ZeroMemory(previous.Token);
            if(pending.Count>=8)throw new InvalidOperationException("Too many pending enrollments.");
            var nonce=RandomNumberGenerator.GetBytes(32);var device=HexId();
            pending.Add(selectedPeer,new(device,nonce,Environment.TickCount64+EnrollmentMs));
            return new(localIp.ToString(),Port,CertificateSha256,device,nonce);
        }
    }
    public void CancelPendingEnrollment(string selectedPeer)
    {
        lock(gate)if(pending.Remove(selectedPeer,out var ticket))CryptographicOperations.ZeroMemory(ticket.Token);
    }
    private static string HexId()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private static bool IsHex(string? text,int length)=>text is not null&&text.Length==length&&text.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private void PrunePending()
    {
        foreach(var entry in pending.Where(x=>Environment.TickCount64>=x.Value.Until).ToArray())
        {
            pending.Remove(entry.Key);CryptographicOperations.ZeroMemory(entry.Value.Token);
        }
    }
    private async Task AcceptLoop()
    {
        while(true)
        {
            TcpClient tcp;try{tcp=await listener.AcceptTcpClientAsync();}catch{return;}
            var peer=tcp.Client.RemoteEndPoint as IPEndPoint;
            if(peer is null||!LanV2Sessions.PrivatePeer(peer.Address.ToString())){tcp.Dispose();continue;}
            lock(gate)
            {
                if(disposed||connections.Count>=MaxConnections){tcp.Dispose();continue;}
                connections.Add(tcp);
            }
            _=Serve(tcp,peer.Address.ToString());
        }
    }
    private async Task Serve(TcpClient tcp,string peer)
    {
        try
        {
            tcp.NoDelay=true;
            using var tls=new SslStream(tcp.GetStream(),false);
            using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{
                ServerCertificate=certificate,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13,
                ClientCertificateRequired=false,AllowRenegotiation=false
            },budget.Token);
            if(!tls.IsAuthenticated||!tls.IsEncrypted)return;
            var req=await ReadRequest(tls,budget.Token);
            if(req is null){await Forbidden(tls,budget.Token);return;}
            if(req.Method=="POST"&&req.Path=="/v2/enroll")
            {
                var issued=Redeem(peer,req.Header("X-Dex-Device"),req.Header("X-Dex-Enroll"));
                if(issued is null){await Forbidden(tls,budget.Token);return;}
                byte[] key=issued.CopyKey();byte[]? body=null;
                try
                {
                    body=JsonSerializer.SerializeToUtf8Bytes(new {id=issued.Id,key=Convert.ToHexStringLower(key)});
                    lock(gate){if(!sessions.IsActive(issued.Id,peer,true))throw new IOException();activeTransfers[tcp]=issued.Id;}
                    await Respond(tls,"200 OK","application/json",body,budget.Token);
                }
                catch{Revoke(issued.Id);throw;}
                finally{CryptographicOperations.ZeroMemory(key);if(body is not null)CryptographicOperations.ZeroMemory(body);issued.Destroy();}
                return;
            }
            var id=req.Header("X-Dex-Id")??"";
            if(req.Method=="GET"&&req.Path=="/v2/challenge")
            {
                var nonce=sessions.IssueChallenge(id,peer,req.Header("X-Dex-Path")??"",authenticatedTls:true);
                if(nonce is null){await Forbidden(tls,budget.Token);return;}
                await Respond(tls,"200 OK","application/json",JsonSerializer.SerializeToUtf8Bytes(new {nonce}),budget.Token);return;
            }
            if(!LanV2Sessions.AllowedPath(req.Path)||!sessions.Authorize(id,peer,req.Header("X-Dex-Nonce")??"",req.Method,req.Path,req.Header("X-Dex-Proof"),authenticatedTls:true))
                {await Forbidden(tls,budget.Token);return;}
            lock(gate){if(!sessions.IsActive(id,peer,true))return;activeTransfers[tcp]=id;}
            if(req.Path=="/v2/events"){await OpenEvents(tcp,tls,id,peer);return;}
            if(req.Path=="/v2/latest")
            {
                byte[] bytes=Encoding.UTF8.GetBytes(snapshot());
                if(bytes.Length>512*1024||!sessions.IsActive(id,peer,true)){await Forbidden(tls,budget.Token);return;}
                await Respond(tls,"200 OK","text/event-stream; charset=utf-8",bytes,budget.Token);return;
            }
            byte[]? sound;
            lock(gate)audio.TryGetValue(req.Path,out sound);
            if(sound is null||!sessions.IsActive(id,peer,true)){await Forbidden(tls,budget.Token);return;}
            await Respond(tls,"200 OK","audio/wav",sound,budget.Token);
        }
        catch(Exception error)
        {
            // Opt-in test fixture only; never log raw exception text, request data, addresses,
            // certificates, tokens or proofs. HResult is sufficient for platform TLS diagnosis.
            TransportDiagnostic?.Invoke(error.GetType().Name+" 0x"+error.HResult.ToString("x8")+
                (error.InnerException is {} inner?" / "+inner.GetType().Name+" 0x"+inner.HResult.ToString("x8"):""));
        }
        finally{lock(gate){connections.Remove(tcp);activeTransfers.Remove(tcp);}tcp.Dispose();}
    }
    private LanV2Sessions.Issued? Redeem(string peer,string? device,string? supplied)
    {
        if(!IsHex(device,32)||!IsHex(supplied,64))return null;
        byte[] secret=Convert.FromHexString(supplied!);
        try
        {
            lock(gate)
            {
                if(disposed)return null;
                PrunePending();
                if(!pending.TryGetValue(peer,out var ticket)||ticket.Device!=device||
                    !CryptographicOperations.FixedTimeEquals(ticket.Token,secret))return null;
                pending.Remove(peer);CryptographicOperations.ZeroMemory(ticket.Token);
                if(peerIds.TryGetValue(peer,out var old))RevokeLocked(old);
                // The only path here is a cryptographically random one-use local approval
                // presented through an actually authenticated, encrypted SslStream.
                var issued=sessions.IssueConfirmed(peer,device!,locallyApproved:true,authenticatedTls:true);
                if(issued!=null)peerIds[peer]=issued.Id;
                return issued;
            }
        }
        finally{CryptographicOperations.ZeroMemory(secret);}
    }
    private async Task<Request?> ReadRequest(Stream stream,CancellationToken token)
    {
        using var head=new MemoryStream();
        var data=new byte[1024];
        while(head.Length<MaxHeader)
        {
            int n=await stream.ReadAsync(data,token);if(n<=0)return null;
            for(int i=0;i<n;i++)if(data[i]>127)return null;
            head.Write(data,0,n);if(head.Length>MaxHeader)return null;
            string text=Encoding.ASCII.GetString(head.GetBuffer(),0,(int)head.Length);
            int end=text.IndexOf("\r\n\r\n",StringComparison.Ordinal);
            if(end<0)continue;
            if(end+4!=text.Length)return null; // no request body/pipelining
            string[] lines=text[..end].Split("\r\n");
            if(lines.Length is <2 or >32)return null;
            var parts=lines[0].Split(' ');
            if(parts.Length!=3||parts[2]!="HTTP/1.1"||parts[0] is not ("GET" or "POST")||
                parts[1] is not ("/v2/enroll" or "/v2/challenge")&&!LanV2Sessions.AllowedPath(parts[1]))return null;
            var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(string line in lines.Skip(1))
            {
                int colon=line.IndexOf(':');if(colon<1)return null;
                string name=line[..colon],value=line[(colon+1)..].Trim(' ');
                if(name.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-')||value.Any(c=>c<' '||c>'~')||!h.TryAdd(name,value))return null;
            }
            if(h.GetValueOrDefault("Host")!=$"{localIp}:{Port}"||h.ContainsKey("Origin")||
                h.ContainsKey("Transfer-Encoding")||h.ContainsKey("Expect")||
                h.TryGetValue("Content-Length",out var length)&&length!="0")return null;
            return new(parts[0],parts[1],h);
        }
        return null;
    }
    private static Task Forbidden(Stream s,CancellationToken t)=>Respond(s,"403 Forbidden","text/plain",[],t);
    private static async Task Respond(Stream s,string status,string type,byte[] bytes,CancellationToken t)
    {
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nCache-Control: no-store\r\nContent-Length: {bytes.Length}\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n"),t);
        if(bytes.Length>0)await s.WriteAsync(bytes,t);
        await s.FlushAsync(t);
    }
    private async Task OpenEvents(TcpClient tcp,Stream tls,string id,string peer)
    {
        var receiver=new Live(tcp,peer);string initial;
        lock(gate)
        {
            if(disposed||!sessions.IsActive(id,peer,true)){receiver.Close();return;}
            if(live.Remove(id,out var old))old.Close();
            initial=snapshot();if(initial.Length>512*1024){receiver.Close();return;}
            live[id]=receiver;UpdateConnectedLocked();
        }
        try
        {
            string response="HTTP/1.1 200 OK\r\nContent-Type: text/event-stream; charset=utf-8\r\nCache-Control: no-store, no-transform\r\nConnection: close\r\nX-Content-Type-Options: nosniff\r\n\r\n"+": connected\n\n"+initial;
            await WriteEvent(tls,id,receiver,response);
            await foreach(var frame in receiver.Queue.Reader.ReadAllAsync())await WriteEvent(tls,id,receiver,frame);
        }
        finally{lock(gate){if(live.TryGetValue(id,out var current)&&ReferenceEquals(current,receiver)){live.Remove(id);UpdateConnectedLocked();}receiver.Close();}}
    }
    private async Task WriteEvent(Stream tls,string id,Live receiver,string text)
    {
        lock(gate)if(disposed||!live.TryGetValue(id,out var current)||!ReferenceEquals(current,receiver)||!sessions.IsActive(id,receiver.Peer,true))throw new IOException();
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await tls.WriteAsync(Encoding.UTF8.GetBytes(text),deadline.Token);await tls.FlushAsync(deadline.Token);
    }
    internal void Publish(string frame)
    {
        if(frame.Length>512*1024)return;
        lock(gate)
        {
            foreach(var item in live.ToArray())
                if(!sessions.IsActive(item.Key,item.Value.Peer,true)||!item.Value.Queue.Writer.TryWrite(frame))
                {live.Remove(item.Key);item.Value.Close();UpdateConnectedLocked();}
        }
    }
    internal void PublishSpeech(byte[] wav,int durationMs)
    {
        if(wav.Length<=0||wav.Length>MaxSpeech)return;
        string path="/v2/audio/"+HexId();
        lock(gate)
        {
            if(disposed)return;
            audio.Add(path,(byte[])wav.Clone());audioOrder.Enqueue(path);
            while(audioOrder.Count>8)audio.Remove(audioOrder.Dequeue());
        }
        Publish("event: speech\ndata: "+JsonSerializer.Serialize(new{duration=durationMs,url=path})+"\n\n");
    }
    public void Revoke(string id){lock(gate)RevokeLocked(id);}
    public void RevokeSelectedPeer(string exactPeer)
    {
        lock(gate)
        {
            if(pending.Remove(exactPeer,out var ticket))CryptographicOperations.ZeroMemory(ticket.Token);
            if(peerIds.TryGetValue(exactPeer,out var id))RevokeLocked(id);
        }
    }
    private void RevokeLocked(string id)
    {
        sessions.Revoke(id);
        foreach(var key in peerIds.Where(e=>e.Value==id).Select(e=>e.Key).ToArray())peerIds.Remove(key);
        if(live.Remove(id,out var stream)){stream.Close();UpdateConnectedLocked();}
        foreach(var transfer in activeTransfers.Where(e=>e.Value==id).ToArray())
        {activeTransfers.Remove(transfer.Key);transfer.Key.Dispose();}
    }
    private void Sweep()
    {
        lock(gate)
        {
            if(disposed)return;PrunePending();
            foreach(var item in peerIds.ToArray())if(!sessions.IsActive(item.Value,item.Key,true))RevokeLocked(item.Value);
        }
    }
    /// <summary>Test-only cleanup probe. Captures the exact temporary CNG container
    /// metadata, never the key bytes, and checks only that container in current-user scope.</summary>
    internal Func<bool>? CaptureWindowsTemporaryKeyProbe()
    {
        if(!OperatingSystem.IsWindows()||windowsKeyName is not {} name||windowsKeyProvider is not {} provider)return null;
        return WindowsProbe(name,provider);
    }
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static Func<bool> WindowsProbe(string name,CngProvider provider)=>()=>OperatingSystem.IsWindows()&&CngKey.Exists(name,provider,CngKeyOpenOptions.None);
    private void DeleteOwnedWindowsKey()
    {
        if(!OperatingSystem.IsWindows()||windowsKeyName is not {} name||windowsKeyProvider is not {} provider)return;
        try
        {
            // Normally certificate.Dispose deletes the non-PersistKeySet container.
            // If Schannel retained it, delete only this listener's captured exact
            // current-user container, never enumerate or delete other certificates.
            if(CngKey.Exists(name,provider,CngKeyOpenOptions.None))
            {
                using var owned=CngKey.Open(name,provider,CngKeyOpenOptions.None);owned.Delete();
            }
            CleanupSucceeded=!CngKey.Exists(name,provider,CngKeyOpenOptions.None);
        }
        catch(CryptographicException)
        {
            try{CleanupSucceeded=!CngKey.Exists(name,provider,CngKeyOpenOptions.None);}catch{CleanupSucceeded=false;}
        }
        catch{CleanupSucceeded=false;}
        if(!CleanupSucceeded)TransportDiagnostic?.Invoke("Temporary current-user TLS key cleanup failed");
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;disposed=true;sweep.Dispose();listener.Stop();sessions.Clear();
            foreach(var item in pending.Values)CryptographicOperations.ZeroMemory(item.Token);
            pending.Clear();peerIds.Clear();foreach(var s in live.Values)s.Close();live.Clear();UpdateConnectedLocked();
            foreach(var tcp in connections)tcp.Dispose();connections.Clear();activeTransfers.Clear();audio.Clear();audioOrder.Clear();
            certificate.Dispose();DeleteOwnedWindowsKey();signingKey.Dispose();
        }
    }
}
