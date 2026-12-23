// SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameTranslator.Core;

/// <summary>TV'de çevirinin oyundaki İngilizce altyazıya göre yeri.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SubtitlePlacement>))]
public enum SubtitlePlacement
{
    /// <summary>İngilizce altyazının üstüne, onu örterek.</summary>
    Cover,
    /// <summary>İngilizce altyazının hemen üstünde.</summary>
    Above,
    /// <summary>İngilizce altyazının hemen altında.</summary>
    Below,
    /// <summary>Ekranda sabit bir yükseklikte (<see cref="SubtitleStyle.BottomPercent"/>).</summary>
    Fixed,
}

/// <summary>TV'de altyazının görünümü. Eski sürümün kaydettiği ayarlarda olmayan alanlar varsayılanla dolar.</summary>
/// <param name="FontSize">36 (küçük), 46 (orta), 58 (büyük), 72 (çok büyük)</param>
/// <param name="BottomPercent">Sabit yerleşimde altyazının ekranın altından uzaklığı, yüzde.</param>
/// <param name="Background">Yazının arkasındaki siyah zeminin koyuluğu, yüzde (0: zemin yok).</param>
/// <param name="StackPrevious">
/// Hızlı konuşmada önceki satır(lar) yeni satırın üstünde kısa süre soluk kalsın mı; kapalıysa yeni satır eskisinin
/// yerine geçer. TV uygulaması 0.9.16 ve sonrası tanır.
/// </param>
public sealed record SubtitleStyle(
    int FontSize = 46,
    int BottomPercent = 7,
    SubtitlePlacement Placement = SubtitlePlacement.Cover,
    int Background = 72,
    bool Bold = false,
    SubtitleTextColor TextColor = SubtitleTextColor.White,
    TvDisplayMode DisplayMode = TvDisplayMode.InApp,
    bool StackPrevious = true, CaptionAppearance? Appearance=null);

/// <summary>
/// Android TV'de PS5 görüntüsünün nasıl gösterildiği. Yalnız Android TV uygulaması kullanır; diğer TV'ler ve OBS
/// katmanı alanı tanımaz.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<TvDisplayMode>))]
public enum TvDisplayMode
{
    /// <summary>HDMI GameTranslator'ın içinde; görüntü hiç gelmezse TV uygulaması kendiliğinden katmana geçer.</summary>
    InApp,
    /// <summary>TV HDMI'yı kendi ekranında gösterir, altyazı üstteki şeffaf katmanda (bazı TV'lerde uygulama içi görüntü siyah kalıyor).</summary>
    Overlay,
}

/// <summary>TV'de altyazı yazısının rengi.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SubtitleTextColor>))]
public enum SubtitleTextColor
{
    White,
    Yellow,
}

/// <summary>Altyazıları TV'ye ileten taraf (gerçekte <see cref="SubtitleServer"/>).</summary>
public interface ISubtitleSender
{
    /// <param name="box">Oyundaki İngilizce altyazının ekrandaki yeri (kenarlara oranla); TV çeviriyi buna göre yerleştirir.</param>
    /// <param name="paragraphs">true ise metin satır satır, sola yaslı gösterilir (görev paneli gibi başlık ve maddeli yazılar).</param>
    /// <param name="replaces">Satır az önce gösterilenin uzamış ya da düzelmiş okumasıdır (<see cref="TextMatch.IsRevision"/>); TV onu öncekinin üstüne yığmaz.</param>
    void SendSubtitle(string text, int durationMs = 15000, TextBox? box = null, bool paragraphs = false, bool replaces = false);
    void SendSubtitleWithLineHeight(string text,int durationMs,TextBox? box,double? lineHeight,bool paragraphs=false,bool replaces=false)=>SendSubtitle(text,durationMs,box,paragraphs,replaces);
    void Clear();
}

public enum SubtitleEventKind { Subtitle, Clear }

/// <summary>Sunucudan geçen ve bilgisayar ekranındaki altyazı penceresinin de gösterdiği olay.</summary>
/// <param name="Replaces">Satır öncekinin uzamış ya da düzelmiş okumasıdır; öncekinin üstüne yığılmaz, yerine geçer.</param>
public sealed record SubtitleEvent(SubtitleEventKind Kind, string Text = "", int DurationMs = 0, bool Paragraphs = false, bool Replaces = false)
{
    public static readonly SubtitleEvent Cleared = new(SubtitleEventKind.Clear);
}

/// <summary>
/// TV uygulamasının bağlandığı yerel Server-Sent Events sunucusu.
/// <c>GET /events</c> akışında <c>subtitle</c>, <c>clear</c> ve <c>style</c> olaylarını yayınlar.
/// </summary>
public interface ISubtitleCoverSender { void Cover(string source,TextBox box); }

public sealed class SubtitleServer(int port = 8787, TimeSpan? pingInterval = null) : ISubtitleSender, ISubtitleCoverSender, IDisposable
{
    private sealed class Client(TcpClient tcp, bool viewer = false, string? tizenToken = null)
    {
        public TcpClient Tcp { get; } = tcp;
        public string? TizenToken { get; } = tizenToken;
        /// <summary>OBS katmanı gibi TV olmayan izleyici: olayları alır ama "TV bağlı" sayısına katılmaz.</summary>
        public bool Viewer { get; } = viewer;
        public Stream Stream { get; } = tcp.GetStream();
        public IPAddress Peer { get; } = ((IPEndPoint)tcp.Client.RemoteEndPoint!).Address;
        /// <summary>Aynı bağlantıya iki yazma iç içe geçmesin.</summary>
        public SemaphoreSlim WriteLock { get; } = new(1, 1);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        // Türkçe harfler ı gibi kaçışlarla değil olduğu gibi gönderilir.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Bağlantı canlı tutma çerçevesi: yorum satırını EventSource görmez; adlı "ping" olayını TV görür ve
    /// bir süre gelmezse yarı açık kalmış bağlantıyı kapatıp yeniden bağlanır (Mac ile aynı).
    /// </summary>
    internal const string PingFrame = ": ping\n\nevent: ping\ndata: {}\n\n";

    public TizenPinPairing TizenPairing { get; } = new();
    private readonly object gate = new();
    private readonly List<Client> clients = [];
    private TcpListener? listener;
    private int activeRequests;
    private Timer? pingTimer;
    private Timer? legacyExpiry;
    private readonly LegacyLanLease legacyLan = new();
    private readonly object secureModeGate=new();
    private SecureLanServer? secureReceiver;
    private bool secureCleanupFailed;
    public SecureLanServer? SecureReceiver=>Volatile.Read(ref secureReceiver);
    // Source-only entry point reserved for the matching native v2 receiver and local
    // confirmation UI. It does not activate from saved addresses or discovery.
    public SecureLanServer StartSecureReceiver(string exactPrivateLocalAddress)
    {
        lock(secureModeGate)
        {
            if(secureReceiver is not null)throw new InvalidOperationException("Secure receiver already running.");
            if(secureCleanupFailed)throw new InvalidOperationException("A previous temporary TLS identity could not be cleaned up.");
            RevokeTemporaryTrustedLegacyLan();
            var secure=new SecureLanServer(exactPrivateLocalAddress,SecureSnapshot);
            secure.Changed+=NotifySecureClientsChanged;
            Volatile.Write(ref secureReceiver,secure);return secure;
        }
    }
    public bool StopSecureReceiver()
    {
        bool stopped=false;
        lock(secureModeGate)
        {
            var previous=Interlocked.Exchange(ref secureReceiver,null);
            if(previous is not null){stopped=true;previous.Changed-=NotifySecureClientsChanged;previous.Dispose();if(!previous.CleanupSucceeded)secureCleanupFailed=true;}
        }
        if(stopped)NotifySecureClientsChanged();
        return !secureCleanupFailed;
    }
    private void NotifySecureClientsChanged()=>ClientsChanged?.Invoke(ConnectedClients);
    private string SecureSnapshot()
    {
        var output=new StringBuilder(PingFrame);
        lock(gate)
        {
            if(lastStyle is {} style)output.Append(StyleFrame(style));
            foreach(var item in latestAreas.Values)
            {
                long remaining=item.Until-Environment.TickCount64;
                if(remaining>0)output.Append(AreaFrame(item.Caption with{DurationMs=(int)remaining}));
            }
        }
        return output.ToString();
    }
    // Called only by a local UI that has explicitly warned about unencrypted LAN access.
    public bool EnableTemporaryTrustedLegacyLan(string exactPeer)
    {
        lock(secureModeGate)
        {
            if(secureCleanupFailed||secureReceiver is not null || !legacyLan.Grant(exactPeer)) return false;
            CloseUnauthorizedLegacyClients();
            return true;
        }
    }
    public void RetainTemporaryTrustedLegacyLanOnlyFor(string exactPeer)
    {
        legacyLan.RetainOnly(exactPeer);
        CloseUnauthorizedLegacyClients();
    }
    public void RevokeTemporaryTrustedLegacyLan()
    {
        legacyLan.Revoke();
        CloseUnauthorizedLegacyClients();
    }
    private void CloseUnauthorizedLegacyClients()
    {
        List<Client> revoked;
        lock(gate) revoked = [..clients.Where(c => !legacyLan.Allows(c.Peer))];
        foreach(var client in revoked) Remove(client);
    }
    private static string LegacyCors(TcpClient tcp) =>
        tcp.Client.RemoteEndPoint is IPEndPoint peer && !LegacyLanLease.IsLoopback(peer.Address)
        ? "Access-Control-Allow-Origin: null\r\n" : "";
    private LanDiscoveryResponder? lanDiscovery;
    private SubtitleStyle? lastStyle;
    private readonly Dictionary<string,(AreaCaption Caption,long Until)> latestAreas=new(StringComparer.Ordinal);
    /// <summary>GET ile verilen dosyalar: dublaj sesleri ve seslendirme modelinin ses örnekleri.</summary>
    private readonly Dictionary<string, (byte[] Data, string Type)> files = new(StringComparer.Ordinal);
    private readonly Queue<string> speechPaths = new();
    private int speechNumber;

    /// <summary>Bağlı TV sayısı değişince çağrılır (iş parçacığı havuzunda).</summary>
    public event Action<int>? ClientsChanged;

    /// <summary>
    /// Altyazı ve temizleme olayları gönderildiği anda buraya da verilir (çağıranın iş parçacığında). Bilgisayar
    /// ekranındaki pencere TV'ye gidenin aynısını gösterir; sunucu başlamamış olsa da çalışır.
    /// </summary>
    public event Action<SubtitleEvent>? EventSent;

    /// <summary>false ise altyazı olayları TV'lere gitmez (altyazı yalnız bilgisayar ekranında); OBS katmanı almaya devam eder.</summary>
    public bool SendsToTv { get; set; } = true;

    /// <summary>Son bağlanan veya /hello sorgulayan istemcinin IP adresi (TV adresi).</summary>
    private string? lastLegacyClientAddress;
    public string? LastClientAddress
    {
        get {var secure=SecureReceiver;return secure is null?lastLegacyClientAddress:secure.LastPeerAddress;}
        private set=>lastLegacyClientAddress=value;
    }

    public int ConnectedClients
    {
        get { lock (gate) return TvCount(); }
    }

    private int TvCount() => clients.Count(c => !c.Viewer)+(SecureReceiver?.ConnectedPeers??0);

    /// <summary>OBS'de "Tarayıcı kaynağı" olarak eklenen altyazı katmanı (<c>GET /obs</c>; Mac ile aynı dosya).</summary>
    public static byte[] ObsOverlay { get; } = LoadObsOverlay();

    private static byte[] LoadObsOverlay()
    {
        using var stream = typeof(SubtitleServer).Assembly.GetManifestResourceStream("obs-overlay.html");
        if (stream is null) return [];
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Sunucuyu başlatır ve dinlenen portu döner (<c>port: 0</c> ise rastgele seçilen port).</summary>
    public Task<int> StartAsync()
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Server.ExclusiveAddressUse = true;
        listener.Start();
        this.listener = listener;
        _ = AcceptLoop(listener);
        var every = pingInterval ?? TimeSpan.FromSeconds(15);
        pingTimer = new Timer(_ => Broadcast(PingFrame), null, every, every);
        legacyExpiry = new Timer(_ => CloseUnauthorizedLegacyClients(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        int actualPort=((IPEndPoint)listener.LocalEndpoint).Port;
        lanDiscovery=LanDiscoveryResponder.TryStart(actualPort);
        return Task.FromResult(actualPort);
    }

    public void Stop()
    {
        StopSecureReceiver();
        legacyExpiry?.Dispose(); legacyExpiry = null;
        legacyLan.Revoke();
        TizenPairing.Stop();
        lanDiscovery?.Dispose();lanDiscovery=null;
        pingTimer?.Dispose();
        pingTimer = null;
        listener?.Stop();
        listener = null;
        List<Client> closing;
        lock (gate)
        {
            closing = [.. clients];
            clients.Clear();
        }
        foreach (var client in closing) client.Tcp.Dispose();
    }

    public void Dispose() => Stop();

    /// <param name="paragraphs">true ise metin satır satır, sola yaslı gösterilir (görev paneli gibi başlık ve maddeli yazılar).</param>
    /// <param name="replaces">TV satırı öncekinin üstüne yığmaz, yerine koyar (<c>replace</c> alanı; eski TV uygulamaları yok sayar).</param>
    public bool TvPresentationEnabled {get;set;} = true;
    public event Action<TextBox>? CoverRequested;
    private string coverSource="";
    public void Cover(string source,TextBox box){
        var a=lastStyle?.Appearance;if(a?.CoverEarly!=true||a.Position!="cover"||coverSource==source)return;
        coverSource=source;if(TvPresentationEnabled)Broadcast(Frame("cover",new SortedDictionary<string,object>{["box"]=BoxJson(box)}));CoverRequested?.Invoke(box);
    }
    public TextBox? DialogueAnchor {get;set;}
    public TextBox? DialogueOutput {get;set;}
    public void SendSubtitle(string text, int durationMs = 15000, TextBox? box = null, bool paragraphs = false, bool replaces = false)=>SendSubtitleWithLineHeight(text,durationMs,box,null,paragraphs,replaces);
    public void SendSubtitleWithLineHeight(string text,int durationMs,TextBox? box,double? lineHeight,bool paragraphs=false,bool replaces=false)
    {
        if(DialogueOutput is {} output && (lastStyle?.Appearance?.Position??"custom")=="custom"){box=output;}
        if(lastStyle?.Appearance is {Ride:false,Position:"above"}&&DialogueAnchor is {} anchor)box=anchor;
        var json = new SortedDictionary<string, object>
        {
            ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["duration"] = durationMs,
            ["text"] = text,
        };
        if(lineHeight is >0 and <.2)json["lineHeight"]=lineHeight.Value;
        if(DialogueOutput is not null&&(lastStyle?.Appearance?.Position??"custom")=="custom")json["customPlacement"]=true;
        if (paragraphs) json["paragraphs"] = true;
        if (replaces) json["replace"] = true;
        if (box is { } b) json["box"] = BoxJson(lastStyle is {} style?CaptionSizing.FitOpaqueCover(b,text,style,lineHeight):b);
        if(TvPresentationEnabled)Broadcast(Frame("subtitle", json), subtitle: true);
        EventSent?.Invoke(new SubtitleEvent(SubtitleEventKind.Subtitle, text, durationMs, paragraphs, replaces));
    }

    /// <summary>Dört basamağa yuvarlanır (decimal: JSON'da 0.8 olarak yazılsın).</summary>
    /// Bölme sondaki sıfırları atar (0.8750 → 0.875).
    private static decimal Round(double value) =>
        Math.Round((decimal)Math.Clamp(value, 0, 1), 4) / 1.000000000000000000000000000000000m;

    public void Clear()
    {
        coverSource="";
        Broadcast(Frame("clear", new SortedDictionary<string, object>()), subtitle: true);
        EventSent?.Invoke(SubtitleEvent.Cleared);
    }

    /// <summary>
    /// "Ekranı çevir" sonuçları: <c>screen</c> olayı her çeviriyi yazının yeri (<c>box</c>), tipik satır yüksekliği
    /// (<c>line</c>, ekrana oranla) ve çok parçalıysa <c>paragraphs</c> ile taşır. TV öncekinin yerine bunları koyar.
    /// </summary>
    public void SendScreen(IReadOnlyList<ScreenTranslation.Item> items, int durationMs)
    {
        var list = items.Select(item =>
        {
            var json = new SortedDictionary<string, object>
            {
                ["box"] = BoxJson(item.Box),
                ["line"] = Round(item.LineHeight),
                ["text"] = item.Translation,
            };
            if (item.Paragraphs) json["paragraphs"] = true;
            return json;
        }).ToList();
        Broadcast(Frame("screen", new SortedDictionary<string, object> { ["duration"] = durationMs, ["items"] = list }), subtitle: true);
    }

    /// <summary>TV'deki "ekranı çevir" çevirilerini kaldırır (altyazıya dokunmaz).</summary>
    /// <summary>Independent caption channel; never clears/replaces the dialogue channel.</summary>
    private static string AreaFrame(AreaCaption caption) => Frame("area", new SortedDictionary<string,object> { ["id"]=caption.Id, ["revision"]=caption.Revision, ["text"]=caption.Text, ["clear"]=caption.Clear, ["duration"]=caption.DurationMs, ["fontSize"]=caption.FontSize, ["background"]=caption.Background, ["appearance"]=(caption.Appearance??new()).Validate(), ["panel"]=caption.Panel!, ["output"]=new { left=caption.Output.Left, top=caption.Output.Top, right=caption.Output.Right, bottom=caption.Output.Bottom } });

    public void SendArea(AreaCaption caption)
    {
        if(!TvPresentationEnabled)return;
        lock(gate){if(caption.Clear)latestAreas.Remove(caption.Id);else latestAreas[caption.Id]=(caption,Environment.TickCount64+caption.DurationMs);}
        Broadcast(AreaFrame(caption),subtitle:true);
    }
    public void ClearAreas(){lock(gate)latestAreas.Clear();Broadcast(Frame("areas-clear",new SortedDictionary<string,object>()),subtitle:true);}

    public void ClearScreen() => Broadcast(Frame("screen-clear", new SortedDictionary<string, object>()), subtitle: true);

    private static SortedDictionary<string, object> BoxJson(TextBox b) => new()
    {
        ["bottom"] = Round(b.Bottom), ["left"] = Round(b.Left), ["right"] = Round(b.Right), ["top"] = Round(b.Top),
    };

    /// <summary>Dosyayı <paramref name="path"/> adresinden verir ("/voices/male_1.wav").</summary>
    public void Publish(byte[] data, string path, string type = "audio/wav")
    {
        lock (gate) files[path] = (data, type);
    }

    /// <summary>
    /// Dublaj sesini TV'ye gönderir: ses <c>/speech/&lt;n&gt;.wav</c> adresinden verilir, <c>speech</c> olayı adresi
    /// bildirir. Son 16 ses tutulur.
    /// </summary>
    public void SendSpeech(byte[] wav, int durationMs)
    {
        if(!TvPresentationEnabled)return;
        string path;
        lock (gate)
        {
            path = $"/speech/{++speechNumber}.wav";
            files[path] = (wav, "audio/wav");
            speechPaths.Enqueue(path);
            while (speechPaths.Count > 16) files.Remove(speechPaths.Dequeue());
        }
        Broadcast(Frame("speech", new SortedDictionary<string, object> { ["duration"] = durationMs, ["url"] = path }),secure:false);
        Volatile.Read(ref secureReceiver)?.PublishSpeech(wav,durationMs);
    }

    /// <summary>TV'de çalan dublajı durdurur.</summary>
    public void StopSpeech() => Broadcast(Frame("speech-stop", new SortedDictionary<string, object>()));

    public void SendStyle(SubtitleStyle style)
    {
        lock (gate) lastStyle = style;
        Broadcast(StyleFrame(style), subtitle: true);
    }

    // --- Bağlantılar ---

    private async Task AcceptLoop(TcpListener listener)
    {
        while (true)
        {
            TcpClient tcp;
            try { tcp = await listener.AcceptTcpClientAsync(); }
            catch { return; }
            if(Interlocked.Increment(ref activeRequests)>32){Interlocked.Decrement(ref activeRequests);tcp.Dispose();continue;}
            _ = Serve(tcp);
        }
    }

    private async Task Serve(TcpClient tcp)
    {
        try
        {
            EnableKeepAlive(tcp.Client);
            // Altyazı çerçeveleri küçüktür; Nagle beklemesi her satırı TV'ye geç ulaştırmasın.
            tcp.NoDelay = true;
            var stream = tcp.GetStream();
            var headers = await ReadRequestHeaders(stream);
            if(headers==null||tcp.Client.RemoteEndPoint is not IPEndPoint peer||!LocalRequestPolicy.Allows(peer.Address,headers)){
                await RespondAndClose(tcp,"403 Forbidden");return;
            }
            var requestLine=headers.Split("\r\n")[0];
            var parts = requestLine?.Split(' ') ?? [];
            if (parts.Length != 3 || parts[2] is not ("HTTP/1.1" or "HTTP/1.0")) { await RespondAndClose(tcp,"403 Forbidden"); return; }
            var method = parts[0];
            var target = parts.Length > 1 ? parts[1] : "";
            var path = target.Split('?')[0];
            // Every non-discovery GET/POST/OPTIONS, including dynamic files and Tizen
            // endpoints, must pass this gate before any route can return data.
            if (!legacyLan.AllowsRequest(peer.Address, headers, method, target))
            {
                await RespondAndClose(tcp,"403 Forbidden"); return;
            }

            if (method == "OPTIONS")
            {
                var optionsHead = "HTTP/1.1 204 No Content\r\n"+LegacyCors(tcp)+"Access-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Headers: Content-Type\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
                await tcp.GetStream().WriteAsync(Encoding.ASCII.GetBytes(optionsHead));
                tcp.Dispose();
            }
            else if (path.StartsWith("/dex-tizen/",StringComparison.Ordinal))
            {
                // Separate authenticated Samsung endpoints; Android/LG/OBS compatibility paths remain unchanged.
                var q=ParseQuery(target);
                if(method=="GET"&&path=="/dex-tizen/challenge"){
                    var (status,nonce)=TizenPairing.RequestChallenge(q.GetValueOrDefault("device"),peer.Address);
                    await RespondAndClose(tcp,TizenStatus(status),nonce is null?"":JsonSerializer.Serialize(new {nonce},JsonOptions));
                }else if(method=="POST"&&path=="/dex-tizen/offer"){
                    var (status,pair)=TizenPairing.Offer(q.GetValueOrDefault("device"),q.GetValueOrDefault("nonce"),q.GetValueOrDefault("proof"),peer.Address);
                    if(pair is not null)CloseRevokedTizenClients();
                    await RespondAndClose(tcp,TizenStatus(status),pair is null?"":JsonSerializer.Serialize(new {token=pair.Token,serverProof=pair.ServerProof},JsonOptions));
                }else if(method=="GET"&&path=="/dex-tizen/resume"){
                    var proof=TizenPairing.Resume(q.GetValueOrDefault("device"),q.GetValueOrDefault("nonce"),q.GetValueOrDefault("proof"));
                    await RespondAndClose(tcp,proof is null?"403 Forbidden":"200 OK",proof is null?"":JsonSerializer.Serialize(new {serverProof=proof},JsonOptions));
                }else if(method=="GET"&&path=="/dex-tizen/status"){
                    await RespondAndClose(tcp,TizenPairing.IsPaired(q.GetValueOrDefault("token"))?"200 OK":"403 Forbidden");
                }else if(method=="GET"&&path=="/dex-tizen/events"){
                    var token=q.GetValueOrDefault("token");
                    if(TizenPairing.IsPaired(token))await OpenStream(tcp,tizenToken:token);
                    else await RespondAndClose(tcp,"403 Forbidden");
                }else if(method=="POST"&&path=="/dex-tizen/forget"){
                    bool forgotten=TizenPairing.Forget(q.GetValueOrDefault("token"));
                    if(forgotten)CloseRevokedTizenClients();
                    await RespondAndClose(tcp,forgotten?"200 OK":"403 Forbidden");
                }else await RespondAndClose(tcp,"404 Not Found");
            }
            else if (method == "GET" && path == "/events") await OpenStream(tcp, target.Contains("viewer=obs", StringComparison.Ordinal));
            else if (method == "GET" && path == "/obs") await RespondAndClose(tcp, ObsOverlay, "text/html; charset=utf-8");
            else if (method == "GET" && path == "/screen") await RespondAndClose(tcp, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(ObsOverlay).Replace("</head>","<style>html,body{background:#0b111c!important}</style></head>")), "text/html; charset=utf-8");
            // TV uygulaması ağdaki bilgisayarı bu yanıtla tanır (Android TV hem gametranslator hem couchsubs arar).
            else if (method == "GET" && path == "/hello")
            {
                if (tcp.Client.RemoteEndPoint is IPEndPoint ep && legacyLan.Allows(ep.Address) && !LegacyLanLease.IsLoopback(ep.Address) && ep.Address.ToString() is { } ip)
                {
                    LastClientAddress = ip;
                }
                await RespondAndClose(tcp, "200 OK", "{\"app\":\"gametranslator\",\"name\":\"GameTranslator\",\"type\":\"gametrans\",\"legacy\":\"couchsubs\",\"product\":\"couchsubs\"}");
            }
            else if (method == "GET" && FindFile(path) is { } file) await RespondAndClose(tcp, file.Data, file.Type);
            else await RespondAndClose(tcp, "404 Not Found");
        }
        catch
        {
            tcp.Dispose();
        }
        finally { Interlocked.Decrement(ref activeRequests); }
    }

    /// <summary>Read complete headers, bounded to 16KB and five seconds.</summary>
    private static async Task<string?> ReadRequestHeaders(Stream stream)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[4096];
        using var head = new MemoryStream();
        while (head.Length < 16384)
        {
            var count = await stream.ReadAsync(buffer,timeout.Token);
            if (count == 0) return null;
            head.Write(buffer, 0, count);
            if(head.Length>16384)return null;
            var text = Encoding.ASCII.GetString(head.GetBuffer(), 0, (int)head.Length);
            var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end >= 0) return text[..end];
        }
        return null;
    }

    private (byte[] Data, string Type)? FindFile(string path)
    {
        lock (gate) return files.TryGetValue(path, out var file) ? file : null;
    }

    private static async Task RespondAndClose(TcpClient tcp, byte[] data, string type)
    {
        var head = $"HTTP/1.1 200 OK\r\n{LegacyCors(tcp)}Content-Type: {type}\r\nCache-Control: no-store\r\n" +
                   $"Content-Length: {data.Length}\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(data);
        tcp.Dispose();
    }

    private static async Task RespondAndClose(TcpClient tcp, string status, string body = "")
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 {status}\r\n{LegacyCors(tcp)}Content-Type: application/json; charset=utf-8\r\nCache-Control: no-store\r\nContent-Length: {bodyBytes.Length}\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        var stream = tcp.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        if (bodyBytes.Length > 0)
        {
            await stream.WriteAsync(bodyBytes);
        }
        tcp.Dispose();
    }

    private static string TizenStatus(int status)=>status switch {
        200=>"200 OK",400=>"400 Bad Request",403=>"403 Forbidden",429=>"429 Too Many Requests",_=>"404 Not Found"
    };
    private static Dictionary<string,string> ParseQuery(string target)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        var split=target.IndexOf('?');
        if(split<0)return result;
        foreach(var part in target[(split+1)..].Split('&')){
            int equals=part.IndexOf('=');
            if(equals<=0)continue;
            string key=Uri.UnescapeDataString(part[..equals]),value=Uri.UnescapeDataString(part[(equals+1)..]);
            if(!result.TryAdd(key,value))return new(StringComparer.Ordinal);
        }
        return result;
    }
    public void RevokeTizenPairing(){TizenPairing.Revoke();CloseRevokedTizenClients();}
    private void CloseRevokedTizenClients()
    {
        List<Client> revoked;
        lock(gate)revoked=[..clients.Where(c=>c.TizenToken is not null&&!TizenPairing.IsPaired(c.TizenToken))];
        foreach(var client in revoked)Remove(client);
    }

    private async Task OpenStream(TcpClient tcp, bool viewer = false, string? tizenToken = null)
    {
        var head = new StringBuilder()
            .Append("HTTP/1.1 200 OK\r\n")
            .Append("Content-Type: text/event-stream; charset=utf-8\r\n")
            .Append("Cache-Control: no-cache, no-transform\r\n")
            .Append("Connection: keep-alive\r\n")
            .Append(LegacyCors(tcp))
            .Append("X-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n\r\n")
            .Append("retry: 2000\n\n")
            .Append(": ping\n\n");
        var client = new Client(tcp, viewer,tizenToken);
        if (!viewer && tcp.Client.RemoteEndPoint is IPEndPoint ep && ep.Address.ToString() is { } ip && ip != "127.0.0.1" && ip != "::1")
        {
            LastClientAddress = ip;
        }
        int count;
        lock (gate)
        {
            if (lastStyle is { } style) head.Append(StyleFrame(style));
            foreach(var item in latestAreas.Values)
            {
                var remaining=item.Until-Environment.TickCount64;
                if(remaining>0)head.Append(AreaFrame(item.Caption with{DurationMs=(int)remaining}));
            }
            if (!legacyLan.Allows(client.Peer) || tizenToken is not null && !TizenPairing.IsPaired(tizenToken)) { client.Tcp.Dispose(); return; }
            clients.Add(client);
            count = TvCount();
        }
        await Write(client, head.ToString());
        ClientsChanged?.Invoke(count);
        await WatchForClose(client);
    }

    /// <summary>İstemci bağlantıyı kapattığında listeden çıkarır.</summary>
    private async Task WatchForClose(Client client)
    {
        var buffer = new byte[1024];
        try
        {
            while (await client.Stream.ReadAsync(buffer) > 0) { }
        }
        catch { }
        Remove(client);
    }

    private void Remove(Client client)
    {
        int count;
        lock (gate)
        {
            if (!clients.Remove(client)) return;
            count = TvCount();
        }
        client.Tcp.Dispose();
        ClientsChanged?.Invoke(count);
    }

    /// <summary>
    /// Gönderim hatası alan bağlantı kopmuş sayılır ve listeden çıkarılır. <paramref name="subtitle"/>: altyazı olayı;
    /// altyazı TV'ye gitmiyorsa yalnız izleyiciler (OBS) alır. Dublaj sesi ve ping her zaman herkese gider.
    /// </summary>
    private void Broadcast(string frame, bool subtitle = false, bool secure = true)
    {
        List<Client> targets;
        var toTvs = !subtitle || SendsToTv;
        lock (gate) targets = [.. clients.Where(c => toTvs || c.Viewer)];
        foreach (var client in targets)
            _ = Write(client, frame).ContinueWith(t => Remove(client), TaskContinuationOptions.OnlyOnFaulted);
        if(secure&&toTvs)Volatile.Read(ref secureReceiver)?.Publish(frame);
    }

    private async Task Write(Client client, string text)
    {
        await client.WriteLock.WaitAsync();
        try
        {
            if (!legacyLan.Allows(client.Peer)) { Remove(client); return; }
            await client.Stream.WriteAsync(Encoding.UTF8.GetBytes(text));
            await client.Stream.FlushAsync();
        }
        finally
        {
            client.WriteLock.Release();
        }
    }

    /// <summary>Sessizce kaybolan TV'ler (fişten çekme, Wi-Fi kopması) TCP canlılık denetimiyle fark edilir.</summary>
    private static void EnableKeepAlive(Socket socket)
    {
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 10);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 5);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (SocketException) { }
    }

    private static string StyleFrame(SubtitleStyle style) =>
        Frame("style", new SortedDictionary<string, object>
        {
            ["background"] = Math.Clamp(style.Background, 0, 100),
            ["bold"] = style.Bold,
            ["bottomPercent"] = style.BottomPercent,
            ["displayMode"] = style.DisplayMode == TvDisplayMode.Overlay ? "overlay" : "inApp",
            ["fontSize"] = style.FontSize,
            ["placement"] = style.Placement.ToString().ToLowerInvariant(),
            ["stackPrevious"] = style.StackPrevious,
            ["appearance"] = (style.Appearance??new()).Validate(),
            ["textColor"] = style.TextColor.ToString().ToLowerInvariant(),
        });

    private static string Frame(string name, SortedDictionary<string, object> json) =>
        $"event: {name}\ndata: {JsonSerializer.Serialize(json, JsonOptions)}\n\n";
}

