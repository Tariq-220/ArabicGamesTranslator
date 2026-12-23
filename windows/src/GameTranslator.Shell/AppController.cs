// SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using GameTranslator.Core;
using GameTranslator.Core.Dubbing;
using GameTranslator.Core.LgTv;
using GameTranslator.RemotePlay;
using GameTranslator.Translation;

namespace GameTranslator.Shell;

/// <summary>
/// Uygulamanın durumu ve akışı (Mac'teki AppModel'in karşılığı): kurulum sihirbazı, çeviriyi
/// başlatma/durdurma, PS5 ve TV durumları. Arayüz bu nesneye bağlanır; olaylar <c>post</c> ile
/// arayüz iş parçacığına aktarılır.
/// </summary>
public sealed class AppController : INotifyPropertyChanged, IDisposable
{
    public const string TvAppId = "com.gametranslator.tv";
    public const int DefaultServerPort = 8787;

    private readonly IAppServices services;
    private readonly IAppStore store;
    private readonly ISettingsStore settingsStore;
    private readonly ISleepGuard sleep;
    private readonly Localizer text;
    private readonly Action<Action> post;

    private OnboardingStep step;
    private byte[]? accountId;
    private RegisteredConsole? console;
    private LgTv? tv;
    private TvAppState tvApp = TvAppState.Unknown;
    /// <summary>Son eşleşmede TV uygulaması açılamadı.</summary>
    private bool tvAppMissing;
    /// <summary>TV uygulaması denetimi sürüyor (bekleme ekranı ve çeviri başlangıcı aynı anda çağırabilir).</summary>
    private bool refreshingTvApp;
    private int? devModeHoursLeft;
    private UserSettings settings;
    private bool isRunning;
    private bool isStarting;
    private SessionState sessionState = SessionState.Disconnected(DisconnectKind.Stopped);
    private int tvClients;
    private string lastSource = "";
    private string lastTranslation = "";
    private TranslatorStatus translatorStatus = TranslatorStatus.Ready;
    private bool ocrMissing;
    private Frame? lastFrame;
    private bool modelDownloading;
    private double modelProgress;
    private string? modelError;
    private Task? modelDownload;

    private SubtitleServer server;
    private readonly SemaphoreSlim serverStartGate = new(1,1);
    private bool serverStarted;
    private volatile bool serverDisposed;
    private IStreamSession? session;
    private IStreamSession? previewSession;
    private IKeeper? keeper;
    private SubtitlePipeline? pipeline;
    /// <summary>Hattın yazı okuyucusu; ek bölgelerin tek seferlik okuması da bunu kullanır.</summary>
    private ITextReader? activeReader;
    private int extraBusy;
    private bool subtitlesPaused;
    /// <summary>Oyundaki altyazının son görüldüğü yer; deneme altyazısı TV'de oraya yerleşir.</summary>
    private TextBox? lastSubtitleBox;
    private Dubber? dubber;
    private string? updateVersion;
    private bool updating;
    private double updateProgress;
    private string? updateError;
    private bool dubbingDownloading;
    private double dubbingProgress;
    private string? dubbingError;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppController(IAppServices services, IAppStore store, ISettingsStore settingsStore, ISleepGuard sleep, Localizer text, Action<Action> post, int serverPort = DefaultServerPort)
    {
        server = new SubtitleServer(serverPort);
        this.services = services;
        this.store = store;
        this.settingsStore = settingsStore;
        this.sleep = sleep;
        this.text = text;
        this.post = post;
        dialogueCardsOnly = store.Load<bool>("dialogue-cards-only");
        quickDialogue = store.Load<bool>("quick-dialogue");
        accountId = store.Load<byte[]>(StoreKeys.AccountId);
        console = store.Load<RegisteredConsole>(StoreKeys.Console);
        tv = store.Load<LgTv>(StoreKeys.Tv);
        settings = settingsStore.Load();
        var ready = accountId is not null && console is not null && tv is not null && store.Load<string>(StoreKeys.TvKey) is not null;
        step = OnboardingStep.Done;
        server.TvPresentationEnabled=!DesktopOnly;
        server.ClientsChanged += OnClientsChanged;
        ConfigureTizenPersistence();
        server.CoverRequested+=box=>post(()=>LiveCoverShown?.Invoke(box));
        _ = Task.Run(async () =>
        {
            try { await StartServerAsync(); } catch { }
            if (settings.TargetLanguage == "tr")
                try { await CommunityPatchManager.Shared.UpdateFromRemoteRepoAsync(); } catch { }
        });
    }

    // --- Durum ---

    public OnboardingStep Step
    {
        get => step;
        set
        {
            // Eşleştirme adımındaki güvenlik duvarı önerisi başka adıma taşınmaz.
            if (Set(ref step, value, [nameof(CanAdvance), nameof(StepNumber)])) ClearFirewallPrompt();
        }
    }
    public static int StepCount => (int)OnboardingStep.Done;
    public int StepNumber => Math.Min((int)step + 1, StepCount);
    public IAppServices Services => services;
    public bool HasAccount => accountId is {Length:8} && !accountId.SequenceEqual(System.Text.Encoding.ASCII.GetBytes("GTPS5ACC"));
    public byte[]? AccountId => accountId;
    public string? AccountIdBase64 => accountId != null && accountId.Length > 0 ? Convert.ToBase64String(accountId) : null;
    public RegisteredConsole? Console => console;
    public SubtitleServer Server => server;
    public CommunityPatchManager PatchManager => CommunityPatchManager.Shared;

    public void SetRegisteredConsole(RegisteredConsole registered)
    {
        console = registered;
        store.Save(StoreKeys.Console, registered);
        Changed(nameof(Console), nameof(CanAdvance), nameof(Ps5StatusText), nameof(Ps5Tone));
    }
    public LgTv? Tv => tv;
    public bool IsRunning { get => isRunning; private set => Set(ref isRunning, value, [nameof(Ps5StatusText), nameof(Ps5Tone), nameof(TvTone)]); }
    public bool IsStarting { get => isStarting; private set => Set(ref isStarting, value); }
    public SessionState SessionState { get => sessionState; private set => Set(ref sessionState, value, [nameof(Ps5StatusText), nameof(Ps5Tone)]); }
    public string Ps5StatusText
    {
        get
        {
            if (isRunning) return StatusText(sessionState, isRunning, text);
            if (console is not null) return $"Eşleşti ({console.Host})";
            return "Eşleşmedi";
        }
    }
    public StatusTone Ps5Tone => isRunning ? Ps5ToneFor(sessionState, isRunning) : (console is not null ? StatusTone.Good : StatusTone.Idle);
    public int TvClients { get => tvClients; private set => Set(ref tvClients, value, [nameof(TvTone), nameof(TvStatusText), nameof(ConnectedTvIp)]); }
    public string? ConnectedTvIp => server.LastClientAddress;
    public StatusTone TvTone => tvClients > 0 ? StatusTone.Good : (tv is not null ? StatusTone.Warning : StatusTone.Idle);
    public string TvStatusText
    {
        get
        {
            if (tvClients > 0) return tvClients == 1 ? $"{tv?.Name ?? "TV"} (Bağlandı)" : $"{tvClients} TV Bağlandı";
            if (tv is not null) return $"{tv.Name} (Bağlantı Bekleniyor)";
            return "TV uygulaması bekleniyor";
        }
    }
    public LineMetrics? LastLineMetrics { get; private set; }
    public bool LastPresentationRestored {get;private set;}
    public string LastSource { get => lastSource; private set => Set(ref lastSource, value); }
    public string LastTranslation { get => lastTranslation; private set => Set(ref lastTranslation, value); }
    public TranslatorStatus TranslatorStatus { get => translatorStatus; private set => Set(ref translatorStatus, value); }
    /// <summary>Bilgisayarda yazı tanıma dili yok; ayarlardan eklenmesi gerekir.</summary>
    private string readingDiagnostics="",lastOcrSource="";
    public string ReadingDiagnostics {get=>readingDiagnostics;private set=>Set(ref readingDiagnostics,value);}
    public string LastOcrSource {get=>lastOcrSource;private set=>Set(ref lastOcrSource,value);}
    public bool OcrMissing { get => ocrMissing; private set => Set(ref ocrMissing, value); }
    /// <summary>Canlı altyazı çevirisi duraklatıldı (Num 0); ek bölge ve serbest alan çevirileri çalışmaya devam eder.</summary>
    public bool SubtitlesPaused { get => subtitlesPaused; private set => Set(ref subtitlesPaused, value); }
    public Frame? LastFrame { get => lastFrame; private set => Set(ref lastFrame, value); }
    public string? ActiveSourceLanguage { get; private set; }
    /// <summary>Sunucunun gerçekten dinlediği port (8787 doluysa rastgele bir port).</summary>
    public int ServerPort { get; private set; } = DefaultServerPort;

    /// <summary>Bu oyun dilinden hedef dile çeviri modeli var mı (ayarlarda listelenecek diller).</summary>
    public bool SupportsLanguage(string source) => services.Translation.IsSupported(source, settings.TargetLanguage);

    public bool ModelInstalled => true;
    public bool ModelDownloading { get => modelDownloading; private set => Set(ref modelDownloading, value); }
    public double ModelProgress { get => modelProgress; private set => Set(ref modelProgress, value); }
    public string? ModelError { get => modelError; private set => Set(ref modelError, value); }

    public UserSettings Settings
    {
        get => settings;
        set
        {
            var old = settings;
            if (!Set(ref settings, value)) return;
            settingsStore.Save(value);
            if(ReadingContentMode=="dialogue")store.Save("DialogueCaptureRegion",value.Region);
            server.DialogueAnchor=new TextBox(settings.Region.Left,settings.Region.Top,settings.Region.Right,settings.Region.Bottom);
            server.SendStyle(PresentationStyle);
            if(pipeline is not null){var a=settings.Style.Appearance??new();pipeline.ReviewedOnly=a.ReviewedOnly;pipeline.StackUp=a.StackUp;pipeline.CenterOnly=a.CenterOnly;}
            if (old.Dubbing != value.Dubbing) DubbingSettingsChanged(old.Dubbing);
            if (isRunning && (old.SourceLanguage != value.SourceLanguage || old.TargetLanguage != value.TargetLanguage
                              || old.OnlineTranslation != value.OnlineTranslation || old.Engine != value.Engine))
            {
                RefreshTranslatorStatus();
                MakePipeline();
            }
            if (isRunning && (old.VideoSource != value.VideoSource || old.DesktopWindowName != value.DesktopWindowName || old.ScreenIndex != value.ScreenIndex))
            {
                RestartStream();
            }
        }
    }

    // --- Sihirbaz ---

    public bool CanAdvance => true;

    public void Advance()
    {
        if (!CanAdvance || step == OnboardingStep.Done) return;
        // Model büyük; kullanıcı diğer adımlarla uğraşırken arka planda iner.
        if (step == OnboardingStep.Welcome) StartModelDownload();
        Step = step + 1;
    }

    public void Back()
    {
        if (step > OnboardingStep.Welcome) Step = step - 1;
    }

    private long psnIdentityEpoch;
    public async Task CompletePsnLoginAsync(Uri redirect)
    {
        var epoch=Interlocked.Increment(ref psnIdentityEpoch);
        byte[] id;
        try{id=await services.AccountIdFromRedirectAsync(redirect);}
        catch(PsnAccountException error){throw new PsnAccountException(error.Failure,error.StatusCode);}
        if(epoch!=Volatile.Read(ref psnIdentityEpoch))throw new OperationCanceledException();
        SavePsnAccount(id);
    }

    public async Task CompletePsnLoginWithCodeAsync(string code)
    {
        var epoch=Interlocked.Increment(ref psnIdentityEpoch);
        byte[] id;
        try{id=await PsnAccount.AccountIdAsync(code);}
        catch(PsnAccountException error){throw new PsnAccountException(error.Failure,error.StatusCode);}
        if(epoch!=Volatile.Read(ref psnIdentityEpoch))throw new OperationCanceledException();
        SavePsnAccount(id);
    }

    public void ForgetPlayStation()
    {
        Interlocked.Increment(ref psnIdentityEpoch);
        if(settings.VideoSource==VideoSourceType.RemotePlay){StopSourcePreview();if(isRunning)Stop();ClearLastFrame();}
        store.Remove(StoreKeys.AccountId);store.Remove(StoreKeys.Console);
        accountId=null;console=null;
        Changed(nameof(HasAccount),nameof(Console),nameof(CanAdvance),nameof(Ps5StatusText),nameof(Ps5Tone));
    }

    private void SavePsnAccount(byte[] id)
    {
        if(id.Length!=8||id.SequenceEqual(System.Text.Encoding.ASCII.GetBytes("GTPS5ACC")))
            throw new PsnAccountException(PsnLoginFailure.BadResponse);
        // Registration keys are bound to the paired PSN user.
        if(accountId is null||!accountId.SequenceEqual(id)){
            if(settings.VideoSource==VideoSourceType.RemotePlay){StopSourcePreview();if(isRunning)Stop();}
            if(console is not null){store.Remove(StoreKeys.Console);console=null;}
        }
        store.Save(StoreKeys.AccountId,id);
        accountId=id;
        Changed(nameof(HasAccount),nameof(Console),nameof(CanAdvance),nameof(Ps5StatusText),nameof(Ps5Tone));
    }

    public async Task<string> InstallAndroidTvAppAsync(string host, Action<TvInstallEvent> onEvent)
    {
        var app = services.BundledApp(TvBrand.AndroidTv)
                  ?? throw new FileNotFoundException("Android TV APK paketi (tv-app\\gametranslator-androidtv_1.0.0.apk) bulunamadı.");
        var version = await services.InstallAndroidAppAsync(host, app, onEvent);
        var target = new LgTv("Android TV", host, TvBrand.AndroidTv);
        server.RevokeTizenPairing();
        server.RetainTemporaryTrustedLegacyLanOnlyFor(target.Host);
        tv = target;
        store.Save(StoreKeys.Tv, target);
        store.Save(StoreKeys.TvAppVersion, version);
        Changed(nameof(Tv));
        TvApp = new TvAppState(TvAppKind.UpToDate, version);

        try
        {
            await StartServerAsync();
            var serverAddr = ServerAddress(target);
            await services.PairTvAsync(target, null, serverAddr);
        }
        catch { }

        return version;
    }

    public Task<IReadOnlyList<ConsoleInfo>> DiscoverConsolesAsync() => services.DiscoverConsolesAsync();

    public async Task RegisterAsync(string host, string pin)
    {
        if (Registration.ParsePin(pin) is not {} value) throw Error(AppError.InvalidPin);
        if (accountId is null || accountId.Length!=8 || accountId.SequenceEqual(System.Text.Encoding.ASCII.GetBytes("GTPS5ACC"))) throw Error(AppError.MissingAccount);
        var epoch=Volatile.Read(ref psnIdentityEpoch);
        RegisteredConsole registered;
        try
        {
            registered = await services.RegisterAsync(host, accountId, value);
        }
        catch (RegistrationException error)
        {
            // PS5 kendi kodunu bildirdiyse yanıt bize ulaşmıştır, güvenlik duvarı sebep değildir.
            if (error.Reason is null && error.Failure != RegistrationFailure.WrongAccount) await OfferFirewallAsync();
            throw RegistrationError(error);
        }
        catch (Exception error) when (error is not AppException)
        {
            await OfferFirewallAsync();
            throw;
        }
        if(epoch!=Volatile.Read(ref psnIdentityEpoch))throw new OperationCanceledException();
        ClearFirewallPrompt();
        console = registered;
        store.Save(StoreKeys.Console, registered);
        Changed(nameof(Console), nameof(CanAdvance), nameof(Ps5StatusText), nameof(Ps5Tone));
    }

    /// <summary>Kullanıcıya gösterilen hata; destek bildirimleri teşhis edilebilsin diye PS5'in kodu da yazılır.</summary>
    private AppException RegistrationError(RegistrationException error)
    {
        var kind = error.Failure switch
        {
            RegistrationFailure.WrongAccount => AppError.WrongAccount,
            RegistrationFailure.WrongCode => AppError.InvalidPin,
            RegistrationFailure.NoAnswer => AppError.ConsoleNoAnswer,
            RegistrationFailure.InUse => AppError.ConsoleInUse,
            RegistrationFailure.ConsoleCrashed => AppError.ConsoleCrashed,
            RegistrationFailure.VersionMismatch => AppError.ConsoleVersion,
            _ => AppError.RegistrationFailed,
        };
        var message = AppException.Describe(kind, text);
        return new AppException(kind, string.IsNullOrEmpty(error.Detail) ? message : $"{message} ({error.Detail})");
    }

    public Task<IReadOnlyList<LgTv>> DiscoverTvsAsync() => services.DiscoverTvsAsync();

    // Android TV reconnects to its saved PC address. Only reopen a stored LG/Tizen keeper;
    // never re-pair or overwrite a saved endpoint simply because the user opens the source.
    public async Task ListenForSavedScreenAsync()
    {
        try { await StartServerAsync(); }
        catch (SocketException) { return; }
        if (tv is { CodePaired: false } && TvClients == 0 && tv.Brand != TvBrand.AndroidTv) keeper?.Reconnect();
    }


    public async Task<string?> PairScreenCodeAsync(string code,CancellationToken token=default,TvBrand brand=TvBrand.AndroidTv){
        if(brand is not (TvBrand.AndroidTv or TvBrand.Lg))throw new ArgumentException("هذا النوع من الشاشات لا يدعم رمز AGTV.");
        await StartServerAsync();var host=await TvCodePairing.ConnectAsync(code,ServerPort,token);if(host is null)return null;
        server.RevokeTizenPairing();
        bool lg=brand==TvBrand.Lg;
        if(lg){keeper?.Stop();keeper=null;store.Remove(StoreKeys.TvKey);}
        server.RetainTemporaryTrustedLegacyLanOnlyFor(host);
        tv=new LgTv(lg?"LG webOS":"Android / Google TV",host,brand,CodePaired:lg);
        store.Save(StoreKeys.Tv,tv);tvAppMissing=false;
        Changed(nameof(Tv),nameof(TvStatusText),nameof(TvTone),nameof(CanInstallTvApp));
        server.SendStyle(PresentationStyle);return host;
    }

    private const string TizenSessionKey = "tizenPairingSession";
    private void ConfigureTizenPersistence()
    {
        if(tv is {Brand:TvBrand.Samsung,CodePaired:true})
            server.TizenPairing.Restore(store.Load<TizenPinPairing.Saved>(TizenSessionKey));
        server.TizenPairing.SessionChanged += value=>{
            if(value is null)store.Remove(TizenSessionKey);else store.Save(TizenSessionKey,value);
        };
    }
    public async Task<string?> PairTizenCodeAsync(string code,CancellationToken token=default){
        await StartServerAsync();
        if(ServerPort!=DefaultServerPort)throw new InvalidOperationException("منفذ ربط سامسونج 8787 مستخدم من تطبيق آخر.");
        var paired=await server.TizenPairing.PairAsync(code,cancellationToken:token);
        if(paired is null)return null;
        keeper?.Stop();keeper=null;
        server.RetainTemporaryTrustedLegacyLanOnlyFor(paired.Host);
        tv=new LgTv("Samsung Tizen",paired.Host,TvBrand.Samsung,CodePaired:true);
        store.Save(StoreKeys.Tv,tv);store.Remove(StoreKeys.TvKey);tvAppMissing=false;
        Changed(nameof(Tv),nameof(TvStatusText),nameof(TvTone));server.SendStyle(PresentationStyle);
        return paired.Host;
    }

    public async Task PairAsync(LgTv target)
    {
        try { await StartServerAsync(); } catch { }
        TvPairing pairing;
        try
        {
            pairing = await services.PairTvAsync(target, store.Load<string>(StoreKeys.TvKey), ServerAddress(target));
        }
        catch
        {
            pairing = new TvPairing("", false);
        }
        if (tv?.Brand != target.Brand || (target.Brand != TvBrand.AndroidTv && tv?.Host != target.Host))
            store.Remove(StoreKeys.TvAppVersion);
        server.RevokeTizenPairing();
        server.RetainTemporaryTrustedLegacyLanOnlyFor(target.Host);
        tv = target;
        store.Save(StoreKeys.Tv, target);
        if (!string.IsNullOrEmpty(pairing.Key))
            store.Save(StoreKeys.TvKey, pairing.Key);
        tvAppMissing = !pairing.Launched;
        Changed(nameof(Tv), nameof(CanAdvance), nameof(CanInstallTvApp), nameof(TvStatusText), nameof(TvTone));
        try
        {
            if (target.Brand == TvBrand.Lg) await RefreshTvAppAsync();
            else _ = RefreshTvAppAsync();
        }
        catch { }
    }

    // --- TV uygulamasını kurma ---

    public TvAppState TvApp
    {
        get => tvApp;
        private set
        {
            tvApp = value;
            Changed(nameof(TvApp));
        }
    }

    /// <summary>LG geliştirici modunun kalan süresi (saat); GameTranslator uzattıktan sonra bilinir.</summary>
    public int? DevModeHoursLeft
    {
        get => devModeHoursLeft;
        private set
        {
            devModeHoursLeft = value;
            Changed(nameof(DevModeHoursLeft));
        }
    }

    /// <summary>Seçili TV'ye uygulamayı GameTranslator kurabilir mi (paket uygulamayla geldi mi)?</summary>
    public bool CanInstallTvApp => tv is { } target &&
        (target.Brand == TvBrand.Lg ? services.BundledTvAppVersion is not null : services.BundledApp(target.Brand) is not null);

    /// <summary>Samsung'un sertifika sayfasını tarayıcıda açar (arayüz atar; testlerde boş kalır).</summary>
    public Action<Uri> OpenInBrowser { get; set; } = _ => { };

    /// <summary>Samsung'da geliştirici modunda "Host PC IP" olarak yazılacak bu bilgisayarın adresi.</summary>
    public string? ComputerAddress => LocalAddress(tv is { Host.Length: > 0 } target ? target.Host : "192.168.1.1");

    /// <summary>
    /// Geliştirici modu açık TV'de uygulamayı eksikse kurar, eskiyse günceller.
    /// Anahtar yoksa ve uygulama çalışıyorsa kullanıcıdan bir şey istenmez.
    /// </summary>
    public async Task RefreshTvAppAsync()
    {
        if (tv is not { CodePaired: false } target || refreshingTvApp) return;
        refreshingTvApp = true;
        try
        {
            switch (target.Brand)
            {
                case TvBrand.Lg: await RefreshLgAppAsync(target); break;
                case TvBrand.Samsung: await RefreshSamsungAppAsync(target); break;
                case TvBrand.AndroidTv: await RefreshAndroidAppAsync(target); break;
            }
        }
        finally
        {
            refreshingTvApp = false;
        }
    }

    private string? InstalledAppVersion => store.Load<string>(StoreKeys.TvAppVersion);

    private bool NeedsInstall(BundledTvApp bundled) =>
        InstalledAppVersion is not { } installed || DevModeInstaller.IsNewer(bundled.Version, installed);

    private async Task RefreshLgAppAsync(LgTv target)
    {
        if (services.BundledTvAppVersion is not { } bundled) return;
        if (!await services.IsDevModeOnAsync(target.Host))
        {
            TvApp = tvAppMissing ? new TvAppState(TvAppKind.DevModeOff) : TvAppState.Unknown;
            return;
        }
        if (store.Load<string>(StoreKeys.TvDevKey) is not { } devKey)
        {
            TvApp = tvAppMissing ? new TvAppState(TvAppKind.NeedsPassphrase) : TvAppState.Unknown;
            return;
        }
        await InstallTvAppAsync(target, devKey, bundled);
    }

    /// <summary>Kurulum hatasında TV'nin verdiği sebep de gösterilir; genel mesaj tek başına sorunu bulmaya yetmiyordu.</summary>
    private static TvAppState FailedState(DevModeException error) =>
        new(TvAppKind.Failed, Error: error.Error,
            Reason: error.Error is DevModeError.InstallFailed or DevModeError.NotEnoughSpace && !string.IsNullOrWhiteSpace(error.Detail)
                ? error.Detail.Trim() : null);

    /// <summary>Samsung: geliştirici modu açıksa uygulamayı imzalayıp kurar. Sertifika yoksa Samsung girişi istenir.</summary>
    private async Task RefreshSamsungAppAsync(LgTv target)
    {
        if (services.BundledApp(TvBrand.Samsung) is not { } bundled) return;
        if (!NeedsInstall(bundled))
        {
            TvApp = new TvAppState(TvAppKind.UpToDate, InstalledAppVersion ?? bundled.Version);
            return;
        }
        if (!await services.IsSamsungDevModeOnAsync(target.Host))
        {
            TvApp = new TvAppState(TvAppKind.DevModeOff);
            return;
        }
        TvApp = new TvAppState(TvAppKind.Working);
        try
        {
            await services.InstallSamsungAppAsync(target.Host, bundled, e => post(() => InstallEvent(e)));
            store.Save(StoreKeys.TvAppVersion, bundled.Version);
            TvApp = new TvAppState(TvAppKind.UpToDate, bundled.Version);
            await OpenTvAppAfterInstallAsync(target);
        }
        catch (DevModeException error)
        {
            TvApp = FailedState(error);
        }
    }

    /// <summary>Android TV: ağda ADB'si açık TV'yi bulur, uygulamayı kurar ve açar.</summary>
    private async Task RefreshAndroidAppAsync(LgTv target)
    {
        if (services.BundledApp(TvBrand.AndroidTv) is not { } bundled) return;
        var host = target.Host;
        if (host.Length == 0 || !await services.IsAndroidDebugOnAsync(host))
        {
            // Uygulama kuruluysa ve TV'de hata ayıklama kapalıysa yapılacak bir şey yok.
            if (!NeedsInstall(bundled))
            {
                TvApp = new TvAppState(TvAppKind.UpToDate, InstalledAppVersion ?? bundled.Version);
                return;
            }
            if ((await services.ScanAndroidTvsAsync()).FirstOrDefault() is not { } found)
            {
                TvApp = new TvAppState(TvAppKind.DevModeOff);
                return;
            }
            host = found;
        }
        TvApp = new TvAppState(TvAppKind.Working);
        try
        {
            var version = await services.InstallAndroidAppAsync(host, bundled, e => post(() => InstallEvent(e)));
            // TV'nin adresi bundan sonra sürüm denetimi için kullanılır.
            var located = target with { Host = host };
            server.RetainTemporaryTrustedLegacyLanOnlyFor(located.Host);
            tv = located;
            store.Save(StoreKeys.Tv, located);
            store.Save(StoreKeys.TvAppVersion, version);
            Changed(nameof(Tv));
            TvApp = new TvAppState(TvAppKind.UpToDate, version);
        }
        catch (DevModeException error)
        {
            TvApp = FailedState(error);
        }
    }

    private void InstallEvent(TvInstallEvent e)
    {
        // Kurulum bittikten sonra gelen geç olay sonucu ezmesin.
        if (TvApp.Kind is not (TvAppKind.Working or TvAppKind.SignIn or TvAppKind.ApproveOnTv)) return;
        switch (e.Kind)
        {
            case TvInstallEventKind.SignIn when e.Url is { } url:
                TvApp = new TvAppState(TvAppKind.SignIn, Url: url);
                OpenInBrowser(url);
                break;
            case TvInstallEventKind.ApproveOnTv:
                TvApp = new TvAppState(TvAppKind.ApproveOnTv);
                break;
            case TvInstallEventKind.Progress when TvApp.Kind == TvAppKind.SignIn:
                TvApp = new TvAppState(TvAppKind.Working);
                break;
        }
    }

    /// <summary>Key Server'dan anahtarı alır (TV ekranındaki parolayla) ve uygulamayı kurar.</summary>
    public async Task InstallTvAppAsync(string passphrase)
    {
        if (tv is not { } target || services.BundledTvAppVersion is not { } bundled) return;
        TvApp = new TvAppState(TvAppKind.Working);
        try
        {
            var devKey = await services.FetchDevKeyAsync(target.Host, passphrase.Trim());
            store.Save(StoreKeys.TvDevKey, devKey);
            await InstallTvAppAsync(target, devKey, bundled);
        }
        catch (DevModeException error)
        {
            TvApp = new TvAppState(TvAppKind.NeedsPassphrase, Error: error.Error);
        }
    }

    private async Task InstallTvAppAsync(LgTv target, string devKey, string bundled)
    {
        TvApp = new TvAppState(TvAppKind.Working);
        try
        {
            var installed = await services.InstalledTvAppVersionAsync(target.Host, devKey);
            if (installed is not null && !DevModeInstaller.IsNewer(bundled, installed))
            {
                TvApp = new TvAppState(TvAppKind.UpToDate, installed);
                await RenewDevSessionIfDueAsync(target, devKey);
                return;
            }
            await services.InstallTvAppAsync(target.Host, devKey);
            TvApp = new TvAppState(TvAppKind.UpToDate, bundled);
            tvAppMissing = false;
            await RenewDevSessionIfDueAsync(target, devKey);
            await OpenTvAppAfterInstallAsync(target);
        }
        catch (DevModeException error) when (error.Error == DevModeError.KeyRefused)
        {
            // Geliştirici modu yeniden açılınca TV yeni anahtar üretir; eskisi işe yaramaz.
            store.Remove(StoreKeys.TvDevKey);
            TvApp = new TvAppState(TvAppKind.NeedsPassphrase);
        }
        catch (DevModeException error)
        {
            TvApp = FailedState(error);
        }
    }

    /// <summary>
    /// LG geliştirici modunun 1000 saatlik süresini günde en çok bir kez baştan başlatır; kullanıcı TV'den uzatmak
    /// zorunda kalmaz.
    /// </summary>
    private async Task RenewDevSessionIfDueAsync(LgTv target, string devKey)
    {
        var last = store.Load<DateTimeOffset?>(StoreKeys.DevSessionRenewed) ?? DateTimeOffset.MinValue;
        if (DateTimeOffset.UtcNow - last < TimeSpan.FromHours(20)) return;
        if (await services.RenewDevSessionAsync(target.Host, devKey) is { } hours)
        {
            DevModeHoursLeft = hours;
            store.Save(StoreKeys.DevSessionRenewed, (DateTimeOffset?)DateTimeOffset.UtcNow);
        }
    }

    private async Task OpenTvAppAfterInstallAsync(LgTv target)
    {
        if (target.CodePaired) return; // TV receiver is opened manually after code pairing.
        if (keeper is not null)
        {
            keeper.Reconnect();
            return;
        }
        try { await services.PairTvAsync(target, store.Load<string>(StoreKeys.TvKey), ServerAddress(target)); }
        catch (Exception) { /* TV uygulaması kuruldu; açılmadıysa kullanıcı açabilir */ }
    }

    /// <summary>TV ağda yeni bir adreste bulundu.</summary>
    public void TvMoved(LgTv moved)
    {
        server.RetainTemporaryTrustedLegacyLanOnlyFor(moved.Host);
        tv = moved;
        store.Save(StoreKeys.Tv, moved);
        Changed(nameof(Tv));
    }

    public void StartModelDownload()
    {
        if (ModelInstalled || modelDownload is { IsCompleted: false }) return;
        ModelDownloading = true;
        ModelError = null;
        var download = services.Translation.DownloadAsync(settings.SourceLanguage, settings.TargetLanguage, new ImmediateProgress(value => post(() => ModelProgress = value)), CancellationToken.None);
        modelDownload = FinishDownload(download);
    }

    private async Task FinishDownload(Task download)
    {
        try
        {
            await download;
            post(() => ModelProgress = 1);
        }
        catch (Exception error)
        {
            post(() => ModelError = error.Message);
        }
        finally
        {
            post(() =>
            {
                ModelDownloading = false;
                Changed(nameof(ModelInstalled), nameof(CanAdvance));
                RefreshTranslatorStatus();
                // Çeviri sürerken model indiyse hat yeni çevirmenle kurulur.
                if (isRunning && TranslatorStatus == TranslatorStatus.Ready) MakePipeline();
            });
        }
    }

    public Task WaitForModelAsync() => modelDownload ?? Task.CompletedTask;

    public void SyncStyle()
    {
        server.SendStyle(PresentationStyle);
    }

    public void SendTestSubtitle()
    {
        server.SendStyle(PresentationStyle);
        // Oyunda henüz altyazı görülmediyse altyazı bölgesinin altına yakın tipik bir yer kullanılır.
        var region = settings.Region;
        var box = lastSubtitleBox ?? new TextBox(0.3, region.Bottom - 0.1, 0.7, region.Bottom - 0.03);
        var msg = "هذه رسالة اختبار من الكمبيوتر. إذا ظهرت على شاشتك فالربط يعمل.";
        server.SendSubtitle(msg, 8000, box);
        post(() => LiveSubtitleShown?.Invoke(msg, 8000, box));
    }

    /// <summary>
    /// Num 0: canlı altyazı çevirisini duraklatır ya da sürdürür. Alan çevirirken sürekli çeviri de TV'de görünüp
    /// karışmasın diye kullanılır. TV'de kısa bir bildirim çıkar. Çeviri sürmüyorsa bir şey yapmaz.
    /// </summary>
    public void ToggleSubtitles()
    {
        if (!isRunning) return;
        var pause = !subtitlesPaused;
        SubtitlesPaused = pause;
        if (pause)
        {
            pipeline?.Reset();
            server.Clear();
            post(() => SubtitlesCleared?.Invoke());
        }
        server.SendStyle(PresentationStyle);
        server.SendSubtitle(text[pause ? "Subtitle translation paused" : "Subtitle translation resumed"], 1800);
    }

    /// <summary>Num 8: ayar ekranı, oyunun şu anki görüntüsünü yeniden alsın.</summary>
    public event Action? SnapshotRequested;

    public void RequestSnapshot() => SnapshotRequested?.Invoke();

    /// <summary>Canlı çeviri metni bilgisayar ekranında da (overlay) gösterilsin diye tetiklenir (metin, süre ms, kutu koordinatı).</summary>
    public double? LastCaptionLineHeight {get;private set;}
    public event Action<string, int, TextBox?>? LiveSubtitleShown;
    public event Action<string, int, TextBox?>? LiveSubtitleRenewed;
    public event Action<TextBox>? LiveCoverShown;

    /// <summary>Son altyazının algılandığı normalize ekran koordinatı kutusu.</summary>
    public TextBox? LastSubtitleBox => lastSubtitleBox;

    /// <summary>Altyazılar temizlendiğinde masaüstü overlay'i kapatılsın diye tetiklenir.</summary>
    public event Action? SubtitlesCleared;

    /// <summary>Çeviri bilgisayarda da gösterilecekse (metin, kalma süresi ms) ile çağrılır.</summary>
    public event Action<string, int>? PcResultReady;

    /// <summary>
    /// 1, 2 ya da 3 numaralı ek bölgeyi şimdi bir kez okuyup çevirir; sonuç ayardaki yere (TV, bilgisayar ya da ikisi) gider
    /// (görev paneli gibi yazılar için). Çeviri sürmüyorsa, bölge kapalıysa ya da önceki istek bitmediyse hiçbir şey yapılmaz.
    /// </summary>
    public async Task<ExtraRegionOutcome> TranslateExtraRegionAsync(int slot)
    {
        if (settings.ExtraRegion(slot) is not { } region) return ExtraRegionOutcome.NotConfigured;
        if (lastFrame is not { } frame) return ExtraRegionOutcome.NotRunning;
        var target = settings.ExtraTarget(slot);
        return (await RunRegionAsync(frame, region, target != ResultTarget.Pc, target != ResultTarget.Tv)).Outcome;
    }

    /// <summary>
    /// Serbest alan (Num 5): verilen karedeki alanı bir kez okuyup çevirir. Sonuç, ayardaki hedefe göre TV'ye de gönderilir;
    /// bilgisayarda gösterilmek üzere her durumda döner (serbest alan penceresi kendisi gösterir).
    /// </summary>
    public Task<(ExtraRegionOutcome Outcome, RegionTranslation.Result? Result)> TranslateAreaAsync(Frame frame, CropRegion region) =>
        RunRegionAsync(frame, region, settings.FreeAreaTarget != ResultTarget.Pc, false);

    private async Task<(ExtraRegionOutcome Outcome, RegionTranslation.Result? Result)> RunRegionAsync(Frame frame, CropRegion region, bool toTv, bool toPcPopup)
    {
        var reader = activeReader;
        if (!isRunning || reader is null) return (ExtraRegionOutcome.NotRunning, null);
        // Tuşa üst üste basılınca ikinci bir okuma başlamaz.
        if (Interlocked.Exchange(ref extraBusy, 1) == 1) return (ExtraRegionOutcome.Busy, null);
        try
        {
            RegionTranslation.Result? result;
            try
            {
                result = await RegionTranslation.TranslateOnceAsync(frame, region, reader, MakeTranslator());
            }
            catch (TranslatorException error)
            {
                post(() => TranslatorStatus = error.Status);
                return (ExtraRegionOutcome.TranslatorUnavailable, null);
            }
            catch
            {
                return (ExtraRegionOutcome.Failed, null);
            }
            if (result is null)
            {
                var message = text["No text found in this area."];
                if (toTv)
                {
                    server.SendStyle(PresentationStyle);
                    server.SendSubtitle(message, 2500, new TextBox(region.Left, region.Top, region.Right, region.Bottom));
                }
                if (toPcPopup) post(() => PcResultReady?.Invoke(message, 2500));
                return (ExtraRegionOutcome.NoText, null);
            }
            var milliseconds = RegionTranslation.DisplayMilliseconds(result.Translation);
            if (toTv)
            {
                server.SendStyle(PresentationStyle);
                server.SendSubtitle(result.Translation, milliseconds, result.Box, result.Structured);
            }
            post(() =>
            {
                LastSource = result.Source;
                LastTranslation = result.Translation;
                if (toPcPopup) PcResultReady?.Invoke(result.Translation, milliseconds);
            });
            return (ExtraRegionOutcome.Shown, result);
        }
        finally
        {
            Volatile.Write(ref extraBusy, 0);
        }
    }

    /// <summary>Süren "ekranı çevir" işi; yeniden basılınca iptal edilir.</summary>
    private CancellationTokenSource? screenWork;
    /// <summary>TV'deki ekran çevirilerinin kalkacağı an; bu andan önce yeniden basmak onları kaldırır.</summary>
    private DateTime screenShownUntil;

    /// <summary>
    /// Num 9: oyunun şu anki karesinin tamamını bir kez okur, her yazı grubunu ayrı çevirip TV'de kendi yerine koyar.
    /// Çeviriler hazırlandıkça TV'ye gider. Çeviri sürerken ya da çeviriler TV'deyken yeniden basmak onları kaldırır.
    /// </summary>
    public async Task<ScreenOutcome> TranslateScreenAsync()
    {
        var reader = activeReader;
        if (!isRunning || reader is null || lastFrame is not { } frame) return ScreenOutcome.NotRunning;
        if (screenWork is { } running)
        {
            running.Cancel();
            screenWork = null;
            HideScreen();
            return ScreenOutcome.Cleared;
        }
        if (DateTime.UtcNow < screenShownUntil)
        {
            HideScreen();
            return ScreenOutcome.Cleared;
        }

        using var work = new CancellationTokenSource();
        screenWork = work;
        server.SendStyle(PresentationStyle);
        server.SendSubtitle(text["Translating the screen…"], 2500);
        try
        {
            var translator = MakeTranslator();
            var items = await ScreenTranslation.TranslateAsync(frame, reader, translator, shown =>
            {
                if (work.IsCancellationRequested) return;
                server.SendScreen(shown, ScreenTranslation.DisplayMilliseconds(shown));
                screenShownUntil = DateTime.UtcNow.AddMilliseconds(ScreenTranslation.DisplayMilliseconds(shown));
            }, work.Token);
            server.Clear();
            if (items.Count == 0)
            {
                server.SendSubtitle(text["No text found on the screen."], 2500);
                return ScreenOutcome.NoText;
            }
            return ScreenOutcome.Shown;
        }
        catch (OperationCanceledException)
        {
            return ScreenOutcome.Cleared;
        }
        catch (TranslatorException error)
        {
            server.Clear();
            post(() => TranslatorStatus = error.Status);
            return ScreenOutcome.TranslatorUnavailable;
        }
        catch
        {
            server.Clear();
            return ScreenOutcome.Failed;
        }
        finally
        {
            if (screenWork == work) screenWork = null;
        }
    }

    private void HideScreen()
    {
        screenShownUntil = default;
        server.ClearScreen();
        server.Clear();
    }

    /// <summary>Kurulumu baştan başlatır (kayıtlı her şeyi siler).</summary>
    public void ResetSetup()
    {
        Interlocked.Increment(ref psnIdentityEpoch);
        Stop();
        server.RevokeTizenPairing();
        foreach (var key in new[] { StoreKeys.AccountId, StoreKeys.Console, StoreKeys.Tv, StoreKeys.TvKey, StoreKeys.TvDevKey, StoreKeys.TvAppVersion }) store.Remove(key);
        accountId = null;
        console = null;
        server.RevokeTemporaryTrustedLegacyLan();
        tv = null;
        tvAppMissing = false;
        TvApp = TvAppState.Unknown;
        Step = OnboardingStep.Welcome;
        Changed(nameof(HasAccount), nameof(Console), nameof(Tv));
    }

    /// <summary>Tüm kullanıcı ayarlarını varsayılana sıfırlar.</summary>
    public void ResetSettings()
    {
        Settings = new UserSettings();
    }

    // --- Çeviri ---

    public void StartSourcePreview()
    {
        if(isRunning)return;
        StopSourcePreview();
        UpdateCaptureRate();
        var preview=services.MakeStream(console,accountId,settings);
        bool native=settings.VideoSource==VideoSourceType.RemotePlay;
        preview.FrameReceived+=frame=>{if(ReferenceEquals(Volatile.Read(ref previewSession),preview))PublishPreview(frame);};
        if(native){
            preview.StateChanged+=state=>post(()=>{if(ReferenceEquals(previewSession,preview)){SessionState=state;UpdateTroubleClocks();}});
            preview.ConsoleMoved+=moved=>post(()=>{if(ReferenceEquals(previewSession,preview))ConsoleMoved(moved);});
        }
        Volatile.Write(ref previewSession,preview);
        try{preview.Start();}catch{StopSourcePreview();throw;}
    }
    public void StopSourcePreview(){
        var old=Interlocked.Exchange(ref previewSession,null);
        old?.Stop();old?.Dispose();
        if(old is not null){Volatile.Write(ref pendingPreview,null);LastFrame=null;}
    }

    public async Task StartAsync()
    {
        // Düğmeye iki kez basılması ya da beklerken tekrar çağrılması ikinci bir oturum açmaz.
        if (isRunning || isStarting) return;
        if (settings.VideoSource == VideoSourceType.RemotePlay && (console is null || accountId is null)) return;
        StopSourcePreview();
        IsStarting = true;
        try
        {
            RefreshTranslatorStatus();
            try { await StartServerAsync(); } catch { /* port açılamadıysa TV durumu "bekleniyor" kalır */ }
            server.SendStyle(PresentationStyle);
            SubtitlesPaused = false;
            if(SessionTranslator is SessionTranslationMemory oldMemory)oldMemory.ResetContributionCandidates();
            MakePipeline();
            MakeAreaSession();
            if (settings.Dubbing.Enabled && DubbingInstalled) MakeDubber()?.Prepare();

            var stream = services.MakeStream(console, accountId, settings);
            AttachSession(stream);

            // TV uygulamasını başlat ve açık tut; TV kapalıysa açıldığında bağlanır.
            if (tv is { CodePaired: false })
            {
                var running = server;
                var tvKeeper = services.MakeKeeper(tv, store.Load<string>(StoreKeys.TvKey), new Dictionary<string, string> { ["server"] = ServerAddress(tv) },
                    () => running.ConnectedClients > 0, moved => post(() => TvMoved(moved)));
                tvKeeper.Start(TimeSpan.FromSeconds(5));
                keeper = tvKeeper;
                _ = RefreshTvAppAsync();
            }

            sleep.Begin();
            IsRunning = true;
            services.BeginSharedDialogueSession();
            UpdateTroubleClocks();
        }
        finally
        {
            IsStarting = false;
        }
    }

    public void Stop()
    {
        bool finishedSession=isRunning;
        StopAreaSession();
        translationQueue?.Dispose();translationQueue=null;
        var oldSession=Interlocked.Exchange(ref session,null);
        oldSession?.Stop();
        oldSession?.Dispose();
        Volatile.Write(ref pendingPreview,null);
        keeper?.Stop();
        keeper = null;
        pipeline?.Reset();
        pipeline = null;
        activeReader = null;
        screenWork?.Cancel();
        screenWork = null;
        if (DateTime.UtcNow < screenShownUntil) server.ClearScreen();
        screenShownUntil = default;
        SubtitlesPaused = false;
        post(() => SubtitlesCleared?.Invoke());
        ActiveSourceLanguage = null;
        StopDubber();
        if (isRunning) sleep.End();
        IsRunning = false;
        if(SessionTranslator is SessionTranslationMemory oldMemory)oldMemory.ResetContributionCandidates();
        if(finishedSession)services.EndSharedDialogueSession();
        LastFrame = null;
        LastSource = "";
        LastTranslation = "";
        SessionState = SessionState.Disconnected(DisconnectKind.Stopped);
        UpdateTroubleClocks();
        firewallRuleSeen = false;
        ClearFirewallPrompt();
    }

    /// <summary>Görüntü giriş kaynağı (Remote Play, Yakalama Kartı, Masaüstü) değişince akışı anında yeniden başlatır.</summary>
    public void RestartStream()
    {
        if (!isRunning) return;
        var oldSession=Interlocked.Exchange(ref session,null);
        oldSession?.Stop();
        oldSession?.Dispose();
        Volatile.Write(ref pendingPreview,null);
        LastFrame = null;

        var stream = services.MakeStream(console, accountId, settings);
        AttachSession(stream);
    }

    /// <summary>Bilgisayar uykudan uyanınca bağlantıları hemen yenile.</summary>
    private void AttachSession(IStreamSession stream)
    {
        // Callbacks from a stopped/replaced stream must not affect the new OCR session.
        stream.StateChanged+=state=>post(()=>{if(ReferenceEquals(session,stream))SessionStateChanged(state);});
        stream.ConsoleMoved+=moved=>post(()=>{if(ReferenceEquals(session,stream))ConsoleMoved(moved);});
        stream.FrameReceived+=frame=>{if(ReferenceEquals(Volatile.Read(ref session),stream))HandleFrame(frame);};
        Volatile.Write(ref session,stream);
        try{stream.Start();}catch{Interlocked.CompareExchange(ref session,null,stream);stream.Dispose();throw;}
    }

    public void SystemResumed()
    {
        session?.ReconnectNow();
        if(settings.VideoSource==VideoSourceType.RemotePlay)previewSession?.ReconnectNow();
        keeper?.Reconnect();
    }

    /// <summary>Çeviri başlamamışken bağlı olmamak bir sorun değildir; nokta gri kalır.</summary>
    public static StatusTone Ps5ToneFor(SessionState state, bool running) =>
        state.Phase == SessionPhase.Streaming ? StatusTone.Good : running ? StatusTone.Warning : StatusTone.Idle;

    public static StatusTone TvToneFor(int clients, bool running) =>
        clients > 0 ? StatusTone.Good : running ? StatusTone.Warning : StatusTone.Idle;

    /// <summary>PS5 durumunun kullanıcıya gösterilecek metni.</summary>
    public static string StatusText(SessionState state, bool running, Localizer text)
    {
        switch (state.Phase)
        {
            case SessionPhase.Streaming: return text["Connected"];
            case SessionPhase.Connecting: return text["Connecting…"];
        }
        if (!running) return text["Not connected"];
        return text[state.Reason?.Kind switch
        {
            DisconnectKind.ConsoleAsleep => "Turn on your PS5",
            DisconnectKind.InUse => "Remote Play is in use on another device",
            DisconnectKind.Refused => "The PS5 refused the connection. Set up the PS5 again.",
            DisconnectKind.LoginPasscode => "The second user has a login passcode on the PS5. Turn it off in Settings › Users and Accounts.",
            _ => "Reconnecting…",
        }];
    }

    public void Dispose()
    {
        // Serialize with the constructor/startup listener. No background start may outlive disposal.
        serverStartGate.Wait();
        try { if (serverDisposed) return; serverDisposed=true; }
        finally { serverStartGate.Release(); }
        try { StopSourcePreview(); Stop(); }
        finally { server.ClientsChanged -= OnClientsChanged; server.Dispose(); }
    }

    // --- İç işleyiş ---

    /// <summary>Okuma hattını güncel dillerle (yeniden) kurar.</summary>
    public bool PreferLatestDialogue {get=>store.Load<bool?>("PreferLatestDialogue")??true;set=>store.Save("PreferLatestDialogue",value);}
    private ReadingTiming? readingTiming;
    public ReadingTiming Timing {get=>readingTiming??= (store.Load<ReadingTiming>("reading-timing-v1")??new(CaptureFps:FastCaptureEnabled?25:12,SettleMs:FasterPresentation?80:120,MinimumDisplayMs:FasterPresentation?450:700)).Validate();set{readingTiming=value.Validate();store.Save("reading-timing-v1",readingTiming);ApplyTiming();Changed(nameof(Timing));}}
    private volatile bool quickDialogue;
    public bool QuickDialogue
    {
        get=>quickDialogue;
        set
        {
            if(quickDialogue==value)return;
            store.Save("quick-dialogue",value);
            quickDialogue=value;
            ApplyTiming();
            Changed(nameof(QuickDialogue));
        }
    }
    private int DialogueCaptureFps => Timing.DialogueCaptureFps(QuickDialogue,DialogueCardsOnly);
    private void UpdateCaptureRate()=>services.SetCaptureFrameRate(Math.Max(DialogueCaptureFps,Timing.PreviewFps));
    private void ApplyTiming()
    {
        UpdateCaptureRate();
        if(pipeline is {} current){
            current.MinimumStableMs=Timing.DialogueSettleMs(QuickDialogue);
            current.MissingTextMs=Timing.GoneMs;
            current.MinimumDisplayMs=Timing.MinimumDisplayMs;
        }
        areaSession?.SetTiming(Timing);
    }
    public bool SpeedBoostEnabled{get=>store.Load<bool>("speed-boost-v1");set{if(value==SpeedBoostEnabled)return;if(value){store.Save("speed-before-v1",Timing);store.Save("speed-boost-v1",true);Timing=Timing with{CaptureFps=Math.Max(20,Timing.CaptureFps),PreviewFps=Math.Min(12,Timing.PreviewFps),SettleMs=Math.Min(40,Timing.SettleMs),AreaReadMs=Math.Min(150,Timing.AreaReadMs??150)};}else{store.Save("speed-boost-v1",false);Timing=store.Load<ReadingTiming>("speed-before-v1")??new();store.Remove("speed-before-v1");}Changed(nameof(SpeedBoostEnabled));}}
    public bool FasterPresentation {get=>store.Load<bool>("FasterPresentation");set{store.Save("FasterPresentation",value);if(pipeline is not null)DialogueReadingPolicy.Configure(pipeline,PreferLatestDialogue,ReadingContentMode,value);Timing=Timing with{SettleMs=value?80:120,MinimumDisplayMs=value?450:700};}}

    public bool FastCaptureEnabled {get=>store.Load<bool>("FastCaptureEnabled");set=>store.Save("FastCaptureEnabled",value);}
    private SubtitleStyle PresentationStyle => settings.Style with {StackPrevious=false,Bold=settings.Style.Bold||settings.Style.Appearance?.BoldLabels==true};
    public CropRegion DialogueCaptureRegion=>store.Load<CropRegion>("DialogueCaptureRegion")??new(.70,.97,.12,.78);
    public string ReadingContentMode {get=>store.Load<string>("ReadingContentMode")??"dialogue";set {if(value!="dialogue"&&ReadingContentMode=="dialogue")store.Save("DialogueCaptureRegion",settings.Region);store.Save("ReadingContentMode",value);}}
    public void PrepareDialogueReading(){
        if(!store.Load<bool>("DialogueRepairV24")){ResetDialogueReading();store.Save("DialogueRepairV24",true);}
        else if(ReadingContentMode!="dialogue"){var region=DialogueCaptureRegion;store.Save("ReadingContentMode","dialogue");Settings=settings with{Region=region};}
    }
    public void ResetDialogueReading(){Stop();store.Save("ReadingContentMode","dialogue");DesktopOverlayEnabled=false;Settings=settings with{Region=new CropRegion(.70,.97,.12,.78)};}

    public string DialogueGame {get=>store.Load<string>("DialogueGame")??"Grand Theft Auto VI";set=>store.Save("DialogueGame",value);}

    public event Action<string,string>? TranslationRejected;
    public event Action<string,string>? LineDiscarded;
    private volatile ReadingAreaSession? areaSession;
    private readonly object areaPresentationGate=new();
    private volatile bool dialogueCardsOnly;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> areaStatus=new();
    public string ReadingAreaStatus(string id)
    {
        if(id=="dialogue")
            return isRunning?"الحوار · حالة المحرك: "+(TranslatorStatus==TranslatorStatus.OutputRejected?"الناتج فارغ أو غير مترجم":TranslatorStatus==TranslatorStatus.ServiceBusy?"المحرك مشغول":TranslatorStatus.ToString()):"ابدأ الترجمة لتفعيل قراءة الحوار";
        if(DialogueCardsOnly)return "موقوفة مؤقتًا · ترجمة الحوارات فقط";
        if(ReadingAreas.FirstOrDefault(a=>a.Id==id)?.Enabled!=true)return "المنطقة موقوفة · لا قراءة أو ترجمة";
        return areaStatus.GetValueOrDefault(id,isRunning?"بانتظار قراءة المنطقة":"ابدأ الترجمة لتفعيل قراءة البطاقات");
    }
    private TranslationWorkQueue? translationQueue;
    public event Action? AreasCleared;
    private void ClearAreas(){server.ClearAreas();post(()=>AreasCleared?.Invoke());}
    public bool HasPaddleOcr=>services.HasPaddleOcr;
    public string DialogueOcrReader
    {
        get=>store.Load<string>("dialogue-ocr-v1")??"windows";
        set{
            if(value==DialogueOcrReader)return;
            store.Save("dialogue-ocr-v1",value);
            if(isRunning)MakePipeline();
        }
    }
    public CropRegion DialogueOutput
    {
        get=>store.Load<CropRegion>("dialogue-output-v1")??new(.65,.83,.10,.90);
        set{var area=ReadingArea.Bound(value);store.Save("dialogue-output-v1",area);server.DialogueOutput=new TextBox(area.Left,area.Top,area.Right,area.Bottom);}
    }
    public void PrepareRebuildAreas()
    {
        if(settingsStore.IsNewInstallation&&!store.Load<bool>("dex-approved-defaults-v1")&&!store.Load<bool>("v024-rebuild-areas")&&store.Load<List<ReadingArea>>("reading-areas-v1") is null&&store.Load<ReadingLayout>("reading-user-baseline-v1") is null){
            var layout=DexDefaults.Layout;var dialogue=layout.Areas.Single(a=>a.Kind==ReadingAreaKind.Dialogue);
            Settings=settings with{Region=dialogue.Source,Style=settings.Style with{FontSize=dialogue.FontSize,Background=dialogue.Background,StackPrevious=false,Appearance=dialogue.Appearance}};
            DialogueOutput=dialogue.Output;ReadingAreas=layout.Areas.Where(a=>a.Kind!=ReadingAreaKind.Dialogue).ToList();
            store.Save("reading-user-baseline-v1",layout);store.Save("DialogueCaptureRegion",dialogue.Source);store.Save("ReadingContentMode","dialogue");
            foreach(var key in new[]{"dex-approved-defaults-v1","v024-rebuild-areas","reading-baseline-before-065","dialogue-and-message-isolation-v1","readable-message-fonts-v1","phone-identity-fixed-size-v1","source-card-layout-v1","DialogueRepairV24"})store.Save(key,true);
        }

        if(!store.Load<bool>("reading-baseline-before-065")){
            var snapshot=CaptureReadingLayout();store.Save("reading-layout-before-065",snapshot);SaveReadingBaseline(snapshot);store.Save("reading-baseline-before-065",true);
        }
        if(!store.Load<bool>("dialogue-and-message-isolation-v1")){
            Settings=settings with{Style=settings.Style with{Appearance=(settings.Style.Appearance??new()) with{MatchSize=false}}};
            ReadingAreas=ReadingAreas.Select(a=>a.Kind is ReadingAreaKind.Menu or ReadingAreaKind.MapCard?a with{Enabled=false}:a).ToList();
            store.Save("dialogue-and-message-isolation-v1",true);
        }
        if(!store.Load<bool>("readable-message-fonts-v1")){
            ReadingAreas=ReadingAreas.Select(a=>a.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification && a.Appearance?.Font is null or "noto"?a with{FontSize=Math.Max(28,a.FontSize),Appearance=(a.Appearance??ReadingArea.DefaultAppearance(a.Kind)) with{Font="tajawal"}}:a).ToList();
            store.Save("readable-message-fonts-v1",true);
        }
        if(!store.Load<bool>("phone-identity-fixed-size-v1")){
            Settings=settings with{Style=settings.Style with{Appearance=(settings.Style.Appearance??new()) with{MatchSize=false}}};
            ReadingAreas=ReadingAreas.Select(a=>a.Kind==ReadingAreaKind.Phone?a with{Appearance=(a.Appearance??ReadingArea.DefaultAppearance(a.Kind)) with{MatchSize=false}}:a).ToList();
            store.Save("phone-identity-fixed-size-v1",true);
        }
        if(!store.Load<bool>("source-card-layout-v1")){
            ReadingAreas=ReadingAreas.Select(a=>a.Kind is ReadingAreaKind.MapCard or ReadingAreaKind.Notification?a with{Structured=true}:a).ToList();
            store.Save("source-card-layout-v1",true);
        }
        if(settings.Style.Appearance is null){
            var r=settings.Region;if(Math.Abs(r.Top-.8)<.001&&Math.Abs(r.Bottom-.918)<.001)r=r with{Bottom=.97};
            Settings=settings with{Region=r,Style=settings.Style with{Appearance=new(Position:"above"),Background=72}};
        }
        if(store.Load<bool>("v024-rebuild-areas"))return;
        Settings=settings with{Region=new(.80,.97,.10,.90),Style=settings.Style with{FontSize=32,Background=72,StackPrevious=false}};
        DialogueOutput=new(.65,.83,.10,.90);
        store.Save("v024-rebuild-areas",true);
    }
    public IReadOnlyList<ReadingArea> ReadingAreas
    {
        get => ReadingArea.Unique(store.Load<List<ReadingArea>>("reading-areas-v1") ?? []).Select(a=>a.Kind==ReadingAreaKind.Phone&&a.Source==new CropRegion(.12,.95,.40,.97)?a with{Source=new(.08,.98,.03,.97)}:a.Kind==ReadingAreaKind.Menu&&a.Source==new CropRegion(.14,.86,.08,.47)&&a.Output==new CropRegion(.14,.86,.50,.90)?ReadingArea.Menu() with{Id=a.Id,Name=a.Name,Enabled=a.Enabled}:a).ToList();
        set { var unique=ReadingArea.Unique(value).Take(24).ToList();var previous=ReadingAreas;if(previous.SequenceEqual(unique))return;store.Save("reading-areas-v1", unique); if(isRunning&&!DialogueCardsOnly){if(areaSession is {} current)current.UpdateAreas(unique);else MakeAreaSession();}foreach(var area in unique){var old=previous.FirstOrDefault(a=>a.Id==area.Id);if(old is null||old.Enabled!=area.Enabled){var trace=new AreaTrace(area.Id,area.Name,"","",area.Enabled?"enabled":"disabled");post(()=>AreaTraceObserved?.Invoke(trace));}} Changed(nameof(ReadingAreas)); }
    }
    public bool DialogueCardsOnly
    {
        get => dialogueCardsOnly;
        set
        {
            if(DialogueCardsOnly==value)return;
            store.Save("dialogue-cards-only",value);
            dialogueCardsOnly=value;
            if(QuickDialogue)UpdateCaptureRate();
            if(isRunning)MakeAreaSession();
            Changed(nameof(DialogueCardsOnly));
        }
    }
    public ReadingLayout CaptureReadingLayout()=>new(1,[new ReadingArea("dialogue","الحوار",ReadingAreaKind.Dialogue,settings.Region,DialogueOutput,FontSize:settings.Style.FontSize,Background:settings.Style.Background,Appearance:settings.Style.Appearance,OcrReader:DialogueOcrReader),..ReadingAreas]);
    public ReadingLayout ReadingBaseline {
        get {var saved=store.Load<ReadingLayout>("reading-user-baseline-v1");if(saved is not null)return saved;var current=CaptureReadingLayout();store.Save("reading-user-baseline-v1",current);return current;}
    }
    private const string DialogueStyleSlotsKey="dialogue-style-slots-v2";
    public const string LegacyDialogueStyleKey="dialogue-personal-style-v1";
    public DialogueStyleSlots DialogueStyles
    {
        get {
            var slots=store.Load<DialogueStyleSlots>(DialogueStyleSlotsKey)??new();
            // A v1 slot was mutable. Preserve it as a custom look, never silently name it original.
            return slots.Saved is null&&store.Load<ReadingArea>(LegacyDialogueStyleKey) is {Kind:ReadingAreaKind.Dialogue} legacy
                ?slots.SaveLook(DialogueStyleSnapshot.From(legacy)):slots;
        }
    }
    public bool HasLegacyDialogueStyle=>store.Load<ReadingArea>(LegacyDialogueStyleKey) is {Kind:ReadingAreaKind.Dialogue};
    public void KeepOriginalDialogueStyle(DialogueStyleSnapshot snapshot)=>
        store.Save(DialogueStyleSlotsKey,DialogueStyles.KeepOriginal(snapshot));
    public void SaveCustomDialogueStyle(DialogueStyleSnapshot snapshot)=>
        store.Save(DialogueStyleSlotsKey,DialogueStyles.SaveLook(snapshot));
    public void SaveReadingBaseline(ReadingLayout layout){var previous=ReadingBaseline;store.Save("reading-user-baseline-previous-v1",previous);store.Save("reading-user-baseline-v1",layout);}
    public event Action<AreaCaption>? AreaCaptionShown;
    public event Action<AreaTrace>? AreaTraceObserved;
    public bool ArabicPacksEnabled {get=>store.Load<bool?>("arabic-ready-packs")??true;set{store.Save("arabic-ready-packs",value);ArabicGamePackStore.Shared.Enabled=value;}}
    private string? ReadyArabic(string game,string source){
        IEnumerable<string?> Candidates(){yield return CommunityCorrections.FindPersonal(game,source);yield return ReviewedArabicExpressions.Find(source);yield return CommunityCorrections.Find(game,source);yield return services.FindSiteReviewedDialogue(game,source);yield return ArabicGameNames.Speaker(source.Trim());yield return ArabicGamePackStore.Shared.Find(game,source);yield return CommunityCorrections.PublicEnabled?DialogueProfile.Reviewed(source,game):null;}
        foreach(var candidate in Candidates()){if(candidate is null)continue;var value=ArabicRegister.Normalize(candidate);if(!ArabicRegister.NeedsRephrase(source,value)&&ArabicOutputQuality.Accepts(source,value))return value;}return null;
    }

    private void StopAreaSession()
    {
        ReadingAreaSession? previous;
        lock(areaPresentationGate){previous=areaSession;areaSession=null;capturePicture=null;tvCaptions.Clear();areaPresentationRevisions.Clear();}
        previous?.Dispose();
        ClearAreas();
    }

    private void MakeAreaSession()
    {
        StopAreaSession();
        if(DialogueCardsOnly)return;
        var enabled=ReadingAreas.Where(a=>a.Enabled).ToList();
        if(enabled.Count==0)return;
        areaStatus.Clear();
        var areaGame=DialogueGame;
        Func<string,string?>? savedArea=translationQueue is not null&&settings.TargetLanguage=="ar"&&SessionTranslator is SessionTranslationMemory areaMemory
            ? text=>areaMemory.ReadSavedIndependentArea(areaGame,text):null;
        var current=new ReadingAreaSession(enabled,()=>services.MakeReader(settings.SourceLanguage) ?? throw new InvalidOperationException("OCR unavailable"),
            new ProfileTranslator(translationQueue?.Areas??MakeTranslator(),DialogueGame,validateArabic:settings.TargetLanguage=="ar",joinLines:false),reviewedLookup:text=>ReadyArabic(DialogueGame,text),isDialogue:(text,box)=>pipeline?.IsDialogueFragment(text,box)??false,game:settings.SourceLanguage.StartsWith("en",StringComparison.OrdinalIgnoreCase)?DialogueGame:null,
            selectReader:area=>services.MakeReader(settings.SourceLanguage,area.OcrReader)??throw new InvalidOperationException("OCR unavailable"),savedLookup:savedArea);
        current.Trace+=entry=>{if(ReferenceEquals(areaSession,current))post(()=>AreaTraceObserved?.Invoke(entry));};
        current.Status+=(id,status)=>{if(ReferenceEquals(areaSession,current))areaStatus[id]=status;};
        current.Caption+=caption=>{
            lock(areaPresentationGate){
                if(!ReferenceEquals(areaSession,current))return;
                if(areaPresentationRevisions.TryGetValue(caption.Id,out var revision)&&revision>=caption.Revision)return;
                areaPresentationRevisions[caption.Id]=caption.Revision;
                var picture=capturePicture;
                if(caption.Clear){
                    tvCaptions.Remove(caption.Id);server.SendArea(caption);
                }
                else if(tvCaptions.TryGetValue(caption.Id,out var cached)&&cached.Picture==picture&&
                    cached.Source.Output==caption.Output&&cached.Source.MapMask==caption.MapMask&&
                    ReferenceEquals(cached.Source.Panel,caption.Panel)&&cached.Source.Appearance==caption.Appearance&&
                    cached.Source.Text==caption.Text&&cached.Source.FontSize==caption.FontSize&&cached.Source.Background==caption.Background)
                {
                    server.SendArea(cached.Output with{Revision=caption.Revision,DurationMs=caption.DurationMs});
                }
                else{
                    var delivered=CapturePicture.ForTelevision(caption,picture);
                    tvCaptions[caption.Id]=(caption,delivered,picture);
                    server.SendArea(delivered);
                }
            }
            post(()=>{if(ReferenceEquals(areaSession,current))AreaCaptionShown?.Invoke(caption);});
        };
        current.ReuseIdenticalFrames=true;areaSession=current;current.SetTiming(Timing);
    }

    private void MakePipeline()
    {
        pipeline?.Reset();
        pipeline = null;
        server.DialogueAnchor=new TextBox(settings.Region.Left,settings.Region.Top,settings.Region.Right,settings.Region.Bottom);
        var output=DialogueOutput;server.DialogueOutput=new TextBox(output.Left,output.Top,output.Right,output.Bottom);
        ActiveSourceLanguage = settings.SourceLanguage;
        var reader = services.MakeReader(settings.SourceLanguage,DialogueOcrReader);
        activeReader = reader;
        OcrMissing = reader is null || !(DialogueOcrReader=="paddle"&&HasPaddleOcr&&settings.SourceLanguage.StartsWith("en",StringComparison.OrdinalIgnoreCase))&&!services.HasOcrLanguage(settings.SourceLanguage);
        if (reader is null) return;
        var engine=MakeTranslator();
        translationQueue?.Dispose();translationQueue=new TranslationWorkQueue(engine);
        var built = new SubtitlePipeline(reader, new ProfileTranslator(translationQueue.Dialogue,DialogueGame,(source,arabic)=>post(()=>TranslationRejected?.Invoke(source,arabic)),validateArabic:settings.TargetLanguage=="ar"), server, new ReadScheduler(changeThreshold: 8, maxReuse: 1));
        LastOcrSource="";ReadingDiagnostics="بانتظار أول قراءة من صورة اللعبة";
        built.OcrObserved+=reading=>post(()=>{LastOcrSource=reading.Text;ReadingDiagnostics=reading.Error is not null?"تعذرت قراءة OCR: "+reading.Error:reading.Text.Length==0?"تصل صورة اللعبة؛ OCR لم يقرأ نصًا داخل المربع بعد":"قرأ OCR نصًا · "+reading.Text.Length+" حرفًا";AreaTraceObserved?.Invoke(new("dialogue","الحوار",reading.Text,"",reading.Error is not null?"ocr_failed":reading.Text.Length==0?"ocr_empty":"ocr_read",Error:reading.Error));});
        built.LineDiscarded+=(source,reason)=>post(()=>LineDiscarded?.Invoke(source,reason));
        built.CaptionCleared+=()=>post(()=>SubtitlesCleared?.Invoke());
        var gameProfile=DialogueGame;built.ReadingFilter=(reading,area)=>ReadingModes.DialogueOnly(ReadingContentMode)?DialogueProfile.DialogueOnly(areaSession?.WithoutInstructionText(reading,area)??reading,area,gameProfile):reading;built.SourceFilter=text=>DialogueProfile.English(text,gameProfile);
        built.OwnedTextFilter=(reading,area)=>ReadingModes.DialogueOnly(ReadingContentMode)?areaSession?.WithoutMessageText(reading,area)??reading:reading;
        DialogueReadingPolicy.Configure(built,PreferLatestDialogue,ReadingContentMode,FasterPresentation);
        var presentation=settings.Style.Appearance??new();built.ReviewedOnly=presentation.ReviewedOnly;built.StackUp=presentation.StackUp;built.CenterOnly=presentation.CenterOnly;
        built.GuardDamagedRereads=settings.SourceLanguage=="en";
        if(settings.TargetLanguage=="ar")built.ReviewedLookup=text=>{
            var reviewed=ReadyArabic(gameProfile,text);
            return reviewed is not null&&ArabicOutputQuality.Accepts(text,reviewed)?ArabicGameNames.Localize(text,reviewed):null;
        };

        LastLineMetrics = null;
        built.MetricsReady += metrics => post(() => { LastLineMetrics = metrics; Changed(nameof(LastLineMetrics)); });
        if(settings.TargetLanguage=="ar"&&engine is SessionTranslationMemory memory)
            built.SavedLookup=text=>memory.ReadSavedDialogue(gameProfile,text);
        if (settings.TargetLanguage == "tr") built.PackLookup = CommunityPatchManager.Shared.Match;
        Action<string,string,bool,bool> present = (source, translation, renewed, restored) =>
        {
            var outputArea=DialogueOutput;
            TextBox? box = (settings.Style.Appearance?.Position??"custom")=="custom"?new TextBox(outputArea.Left,outputArea.Top,outputArea.Right,outputArea.Bottom):settings.Style.Appearance?.Ride==false?new TextBox(settings.Region.Left,settings.Region.Top,settings.Region.Right,settings.Region.Bottom):built.LastBox;
            var ms = built.DisplayDurationMs;var display=built.DisplayText;
            post(() =>
            {
                LastSource = source;LastCaptionLineHeight=CaptionSizing.LineHeight(source,built.LastBox);
                LastPresentationRestored=restored;
                LastTranslation = translation;
                if (box is not null) lastSubtitleBox = box;
                var targetBox = box ?? lastSubtitleBox ?? (settings.Region is { } r
                    ? new TextBox(r.Left, r.Top, r.Right, r.Bottom)
                    : null);
                if(renewed)LiveSubtitleRenewed?.Invoke(display,ms,targetBox);else LiveSubtitleShown?.Invoke(display, ms, targetBox);
            });
        };
        built.PairShown+=(s,t)=>{
            // Never contribute discarded OCR, manual screen translations,
            // restored/cached captions, phone messages or area cards.
            if(isRunning&&ReferenceEquals(pipeline,built)&&built.LastOrigin=="motor"&&
                ReadingModes.DialogueOnly(ReadingContentMode)&&settings.SourceLanguage=="en"&&settings.TargetLanguage=="ar"&&
                engine is SessionTranslationMemory sessionMemory)
                sessionMemory.AcceptShownDialogue(s,t);
            present(s,t,false,false);
        };built.PairRestored+=(s,t)=>present(s,t,false,true);built.CaptionRenewed+=()=>{if(built.LastPair is {} p)present(p.Source,p.Translation,true,false);};
        // Model bu arada inmiş olabilir; her çeviri sonucu durumu günceller.
        built.TranslationResult += error => post(() => TranslatorStatus = error ?? TranslatorStatus.Ready);
        built.SpeechReady += lines => post(() => Speak(lines));
        pipeline = built;ApplyTiming();
        if(isRunning)MakeAreaSession();
    }

    public ITextTranslator? SessionTranslator { get; set; }

    private ITextTranslator MakeTranslator()
    {
        if(SessionTranslator is not null)return SessionTranslator;
        var local = MakeLocalTranslator();

        if (settings.Engine == TranslationEngine.Gemini && HasGeminiKey)
        {
            if (store.Load<string>(StoreKeys.GeminiKey) is { Length: > 0 } key &&
                services.MakeGeminiTranslator(key, local is UnavailableTranslator ? null : local) is { } gemini)
            {
                return gemini;
            }
        }
        else if (settings.Engine == TranslationEngine.DeepL && HasDeepLKey)
        {
            if (store.Load<string>(StoreKeys.DeepLKey) is { Length: > 0 } key &&
                services.MakeOnlineTranslator(key, local is UnavailableTranslator ? null : local) is { } online)
            {
                return online;
            }
        }

        return local;
    }

    private ITextTranslator MakeLocalTranslator()
    {
        var translation = services.Translation;
        var (source, target) = (settings.SourceLanguage, settings.TargetLanguage);
        return translation.Create(source, target);
    }

    /// <summary>Kayıtlı bir Google Gemini anahtarı var mı.</summary>
    public bool HasGeminiKey => store.Load<string>(StoreKeys.GeminiKey) is { Length: > 0 };

    /// <summary>Gemini anahtarını dener; geçerliyse kaydeder ve Gemini'yi aktif model yapar.</summary>
    public bool PreviewUpdates { get=>store.Load<bool?>("previewUpdates")??false; set {store.Save("previewUpdates",value);Changed();} }
    public bool AutoUpdateEnabled { get=>store.Load<bool?>("autoUpdate")??true; set {store.Save("autoUpdate",value);Changed();} }
    public bool NativePlayStationEnabled {get=>store.Load<bool>("NativePlayStationEnabled");set=>store.Save("NativePlayStationEnabled",value);}
    public bool PreferPlayStation {get=>store.Load<bool>("PreferPlayStation");set=>store.Save("PreferPlayStation",value);}
    public bool DeepLRaceEnabled { get=>store.Load<bool>("deepl-race-enabled");set=>store.Save("deepl-race-enabled",value); }
    public bool DeepLRaceWithGemini { get=>store.Load<bool>("deepl-race-gemini");set=>store.Save("deepl-race-gemini",value); }
    public ITextTranslator CreateSavedGeminiTranslator()
    {
        var key=store.Load<string>(StoreKeys.GeminiKey)??throw new InvalidOperationException("No saved Gemini key");
        return services.MakeGeminiTranslator(key,null)??throw new InvalidOperationException("Gemini unavailable");
    }
    public int DeepLModeChoice {get=>store.Load<int>("DeepLModeChoice");set=>store.Save("DeepLModeChoice",value);}
    public ITextTranslator CreateSavedDeepLTranslator()
    {
        var key=store.Load<string>(StoreKeys.DeepLKey)??throw new InvalidOperationException("No saved DeepL key");
        return services.MakeOnlineTranslator(key,null)??throw new InvalidOperationException("DeepL unavailable");
    }
    public Task<string> TestSavedDeepLTranslationAsync() =>
        CreateSavedDeepLTranslator().TranslateAsync("Open the door.");
    public bool DesktopOnly
    {
        get=>store.Load<bool>("desktop-only-v1");
        set{
            if(value==DesktopOnly)return;
            store.Save("desktop-only-v1",value);
            server.TvPresentationEnabled=!value;
            if(value){server.Clear();server.ClearAreas();server.ClearScreen();}
            Changed(nameof(DesktopOnly));
        }
    }
    public bool DesktopOverlayEnabled {get=>store.Load<bool>("DesktopOverlayEnabled");set=>store.Save("DesktopOverlayEnabled",value);}
    public bool ReadingRecoveryApplied {get=>store.Load<bool>("ReadingRecoveryV1");set=>store.Save("ReadingRecoveryV1",value);}
    public int ArabicEngineChoice { get => store.Load<int>("ArabicEngineChoice"); set => store.Save("ArabicEngineChoice",value); }
    public Task<OnlineKeyCheck> TestSavedGeminiKeyAsync() => store.Load<string>(StoreKeys.GeminiKey) is { Length: >0 } key
        ? services.CheckGeminiKeyAsync(key) : Task.FromResult(new OnlineKeyCheck(OnlineKeyState.Invalid));
    public async Task<OnlineKeyCheck> SetGeminiKeyAsync(string key, bool persistUnverified=false)
    {
        key = key.Trim();
        if(persistUnverified) {
            if(string.IsNullOrWhiteSpace(key))return new OnlineKeyCheck(OnlineKeyState.Invalid);
            store.Save(StoreKeys.GeminiKey,key);
            Changed(nameof(HasGeminiKey));
        }
        var check = await services.CheckGeminiKeyAsync(key);
        if (check.State is OnlineKeyState.Valid or OnlineKeyState.QuotaExceeded)
        {
            store.Save(StoreKeys.GeminiKey, key);
            Changed(nameof(HasGeminiKey));
            Settings = settings with { Engine = TranslationEngine.Gemini, OnlineTranslation = true };
            if (isRunning) MakePipeline();
            RefreshTranslatorStatus();
        }
        return check;
    }

    public void RemoveGeminiKey()
    {
        store.Remove(StoreKeys.GeminiKey);
        Changed(nameof(HasGeminiKey));
        Settings = settings with { Engine = TranslationEngine.DirectML };
        if (isRunning) MakePipeline();
        RefreshTranslatorStatus();
    }

    /// <summary>DeepL yalnız İngilizce→Türkçe için açılır (ayar ekranındaki dil seçenekleri de bunlar).</summary>
    private bool OnlineTranslationActive =>
        settings.OnlineTranslation && settings.SourceLanguage == "en" && settings.TargetLanguage == "tr" && HasDeepLKey;

    /// <summary>Kayıtlı bir DeepL anahtarı var mı (anahtarın kendisi arayüze hiç dönmez).</summary>
    public bool HasDeepLKey => store.Load<string>(StoreKeys.DeepLKey) is { Length: > 0 };

    /// <summary>Anahtar denenir; geçerliyse (kotası bitmiş olsa da) şifreli depoya yazılır ve çevrimiçi çeviri açılır.</summary>
    public async Task<OnlineKeyCheck> SetDeepLKeyAsync(string key)
    {
        key = key.Trim();
        var check = await services.CheckOnlineKeyAsync(key);
        if (check.State is OnlineKeyState.Valid or OnlineKeyState.QuotaExceeded)
        {
            store.Save(StoreKeys.DeepLKey, key);
            Changed(nameof(HasDeepLKey));
            Settings = settings with { Engine = TranslationEngine.DeepL, OnlineTranslation = true };
            if (isRunning) MakePipeline();
            RefreshTranslatorStatus();
        }
        return check;
    }

    /// <summary>Kayıtlı anahtarın bu ayki kullanımı.</summary>
    public Task<OnlineKeyCheck> CheckDeepLKeyAsync() =>
        store.Load<string>(StoreKeys.DeepLKey) is { Length: > 0 } key ? services.CheckOnlineKeyAsync(key)
            : Task.FromResult(new OnlineKeyCheck(OnlineKeyState.Invalid));

    public void RemoveDeepLKey()
    {
        store.Remove(StoreKeys.DeepLKey);
        Changed(nameof(HasDeepLKey));
        Settings = settings with { Engine = TranslationEngine.DirectML, OnlineTranslation = false };
        if (isRunning) MakePipeline();
        RefreshTranslatorStatus();
    }

    private void RefreshTranslatorStatus()
    {
        TranslatorStatus = TranslatorStatus.Ready;
    }

    /// <summary>PS5'in adresi değişti: sonraki açılışlar yeni adresle başlasın.</summary>
    private void ConsoleMoved(RegisteredConsole moved)
    {
        if (console is null) return;
        console = moved;
        store.Save(StoreKeys.Console, moved);
        Changed(nameof(Console));
    }

    private void SessionStateChanged(SessionState state)
    {
        SessionState = state;
        UpdateTroubleClocks();
        // Bağlantı koptuysa TV'de eski altyazı kalmasın.
        if (state.Phase == SessionPhase.Disconnected)
        {
            pipeline?.Reset();
            server.Clear();
            dubber?.Stop();
        }
    }

    private Frame? pendingPreview;
    private int previewPosted;
    public event Action<Frame>? VideoFrameObserved;
    private void PublishPreview(Frame frame)
    {
        VideoFrameObserved?.Invoke(frame);
        Volatile.Write(ref pendingPreview,frame);
        if(Interlocked.Exchange(ref previewPosted,1)!=0)return;
        post(()=>{LastFrame=Volatile.Read(ref pendingPreview);Volatile.Write(ref previewPosted,0);});
    }
    public void FeedFrame(Frame frame) => HandleFrame(frame);
    public void ClearLastFrame() => post(() => LastFrame = null);

    private readonly FrameSampleGate dialogueSampling=new(),areaSampling=new();
    private TextBox? capturePicture;
    private readonly Dictionary<string,long> areaPresentationRevisions=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(AreaCaption Source,AreaCaption Output,TextBox? Picture)> tvCaptions=new(StringComparer.Ordinal);
    private (int width,int height) pictureSize;
    private long lastPictureCheck;
    private Frame? pictureFrame;
    private async void HandleFrame(Frame frame)
    {
        var arrived=Environment.TickCount64;
        PublishPreview(frame);
        var fps=DialogueCaptureFps;
        var areas=areaSession;
        var areaDue=areas is not null&&areaSampling.Due(arrived,fps);
        var current=subtitlesPaused?null:pipeline;
        var dialogueDue=current is not null&&dialogueSampling.TryBegin(arrived,fps);
        if(!areaDue&&!dialogueDue)return;
        try
        {
            if(areaDue&&settings.VideoSource==VideoSourceType.DesktopScreen&&!ReferenceEquals(frame,pictureFrame))
            {
                pictureFrame=frame;
                bool resized=pictureSize!=(frame.Width,frame.Height);
                if(frame.VideoPicture is {} video){
                    lock(areaPresentationGate)capturePicture=video;
                    pictureSize=(frame.Width,frame.Height);lastPictureCheck=arrived;
                }
                else if(resized||arrived-lastPictureCheck>=500){
                    pictureSize=(frame.Width,frame.Height);lastPictureCheck=arrived;
                    var measured=CapturePicture.Find(frame);
                    lock(areaPresentationGate)capturePicture=measured;
                }
            }
            else if(areaDue&&settings.VideoSource!=VideoSourceType.DesktopScreen&&capturePicture is not null)
                lock(areaPresentationGate)capturePicture=null;

            if(dialogueDue)await current!.ProcessAsync(frame,settings.Region,arrived);
        }
        catch
        {
            // A bad capture must not interrupt the stream or hold the OCR slot.
        }
        finally
        {
            if(dialogueDue)dialogueSampling.Complete();
            if(areaDue&&areas is not null&&ReferenceEquals(areas,areaSession))_=areas.ProcessAsync(frame);
        }
    }

    private async Task StartServerAsync()
    {
        // The constructor starts listening in the background; Start/Listen/Pair can
        // enter concurrently. One gate owns the server, fallback and published port.
        await serverStartGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(serverDisposed, this);
            if (serverStarted) return;
            try
            {
                ServerPort = await server.StartAsync().ConfigureAwait(false);
            }
            catch (SocketException)
            {
                // If the fixed port is occupied, choose one free port and retain a single listener.
                server.ClientsChanged -= OnClientsChanged;
                server.Dispose();
                server = new SubtitleServer(0){TvPresentationEnabled=!DesktopOnly};
                server.ClientsChanged += OnClientsChanged;
                server.CoverRequested+=box=>post(()=>LiveCoverShown?.Invoke(box));
                ConfigureTizenPersistence();
                ServerPort = await server.StartAsync().ConfigureAwait(false);
            }
            serverStarted = true;
        }
        finally { serverStartGate.Release(); }
    }

    private void OnClientsChanged(int count) => post(() =>
    {
        if(serverDisposed)return;
        TvClients = count;
        UpdateTroubleClocks();
    });

    /// <summary>TV ile aynı ağdaki bilgisayar adresi.</summary>
    private string ServerAddress(LgTv target) => $"http://{LocalAddress(target.Host) ?? "127.0.0.1"}:{ServerPort}";

    public static string? LocalAddress(string near)
    {
        IPAddress? target = null;
        if (!string.IsNullOrEmpty(near)) IPAddress.TryParse(near, out target);

        if (target is not null && IPAddress.IsLoopback(target))
            return IPAddress.Loopback.ToString();

        // A local-only or restricted host may not allow interface discovery.
        // Report no LAN address; callers can still use their existing loopback fallback.
        NetworkInterface[] interfaces;
        try { interfaces = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { return null; }

        string? fallback = null;
        foreach (var network in interfaces)
        {
            if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            foreach (var unicast in network.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var ip = unicast.Address.ToString();
                if (ip.StartsWith("127.") || ip.StartsWith("169.254.")) continue;

                if (target != null && target.AddressFamily == AddressFamily.InterNetwork)
                {
                    try
                    {
                        var mask = unicast.IPv4Mask.GetAddressBytes();
                        var address = unicast.Address.GetAddressBytes();
                        var wanted = target.GetAddressBytes();
                        if (Enumerable.Range(0, 4).All(i => (address[i] & mask[i]) == (wanted[i] & mask[i]))) return ip;
                    }
                    catch { }
                }

                if (ip.StartsWith("192.168.") || ip.StartsWith("10.")) return ip;
                fallback ??= ip;
            }
        }
        return fallback;
    }

    // --- Windows Güvenlik Duvarı ---

    /// <summary>PS5 bu kadar süre "Yeniden bağlanıyor…" kalırsa güvenlik duvarı kuralına bakılır.</summary>
    public static readonly TimeSpan Ps5TroubleDelay = TimeSpan.FromSeconds(20);
    /// <summary>TV uygulaması bu kadar süre bağlanmazsa güvenlik duvarı kuralına bakılır.</summary>
    public static readonly TimeSpan TvWaitDelay = TimeSpan.FromSeconds(60);

    private FirewallPrompt firewallPrompt;
    /// <summary>Bu çeviri oturumunda kural bulundu; her denetimde kurallar yeniden taranmaz.</summary>
    private bool firewallRuleSeen;
    private bool checkingFirewall;
    private DateTime? ps5TroubleSince;
    private DateTime? tvWaitingSince;

    /// <summary>Güvenlik duvarı kartı ya da eşleştirme adımındaki düğme; yalnız kural eksikken önerilir.</summary>
    public FirewallPrompt FirewallPrompt { get => firewallPrompt; private set => Set(ref firewallPrompt, value); }

    /// <summary>Zaman (testlerde ileri sarılır).</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>
    /// Ana ekran birkaç saniyede bir çağırır: PS5 20 saniyedir yeniden bağlanıyorsa ya da TV 60 saniyedir bağlanmadıysa ve
    /// güvenlik duvarında GameTranslator'a izin yoksa kart önerilir. İkisi de bağlanınca kart kalkar.
    /// </summary>
    public async Task CheckConnectionsAsync()
    {
        UpdateTroubleClocks();
        if (!isRunning || services.Firewall is not { } firewall) return;
        if (ps5TroubleSince is null && tvWaitingSince is null)
        {
            ClearFirewallPrompt();
            return;
        }
        var now = Clock();
        var stuck = now - ps5TroubleSince >= Ps5TroubleDelay || now - tvWaitingSince >= TvWaitDelay;
        if (!stuck || firewallPrompt != FirewallPrompt.None || firewallRuleSeen || checkingFirewall) return;
        checkingFirewall = true;
        try
        {
            var hasRule = await HasFirewallRuleAsync(firewall);
            if (!isRunning) return;
            if (hasRule) firewallRuleSeen = true;
            else FirewallPrompt = FirewallPrompt.Offer;
        }
        finally
        {
            checkingFirewall = false;
        }
    }

    /// <summary>
    /// Kuralı yönetici izniyle ekler. Çeviri sürüyorsa PS5 ve TV hemen yeniden denenir; eşleştirmede kullanıcı yeni
    /// kodla yeniden bağlanır.
    /// </summary>
    public async Task<bool> AllowThroughFirewallAsync()
    {
        if (services.Firewall is not { } firewall || firewallPrompt == FirewallPrompt.Working) return false;
        FirewallPrompt = FirewallPrompt.Working;
        bool added;
        try { added = await firewall.AddRuleAsync(); }
        catch (Exception) { added = false; }
        FirewallPrompt = added ? FirewallPrompt.Allowed : FirewallPrompt.Failed;
        if (!added) return false;
        firewallRuleSeen = true;
        if (isRunning)
        {
            session?.ReconnectNow();
            keeper?.Reconnect();
        }
        return true;
    }

    /// <summary>Eşleştirme başarısız oldu: kural eksikse düğme önerilir.</summary>
    private async Task OfferFirewallAsync()
    {
        if (services.Firewall is not { } firewall || firewallPrompt == FirewallPrompt.Working) return;
        FirewallPrompt = await HasFirewallRuleAsync(firewall) ? FirewallPrompt.None : FirewallPrompt.Offer;
    }

    /// <summary>Kurallar arka planda taranır; okunamazsa kural var sayılır (yersiz öneri yapılmaz).</summary>
    private static async Task<bool> HasFirewallRuleAsync(IFirewall firewall)
    {
        try { return await Task.Run(firewall.HasRule); }
        catch (Exception) { return true; }
    }

    private void ClearFirewallPrompt()
    {
        if (firewallPrompt != FirewallPrompt.Working) FirewallPrompt = FirewallPrompt.None;
    }

    /// <summary>
    /// PS5'in ve TV'nin ne zamandan beri bağlanamadığı. PS5 uykudaysa, başka cihazdaysa ya da bağlantıyı reddettiyse
    /// sorun güvenlik duvarı değildir; sayılmaz.
    /// </summary>
    private void UpdateTroubleClocks()
    {
        var now = Clock();
        var ps5Trouble = isRunning && sessionState.Phase != SessionPhase.Streaming && sessionState.Reason?.Kind is not
            (DisconnectKind.ConsoleAsleep or DisconnectKind.InUse or DisconnectKind.Refused or DisconnectKind.LoginPasscode);
        ps5TroubleSince = ps5Trouble ? ps5TroubleSince ?? now : null;
        tvWaitingSince = isRunning && tvClients == 0 ? tvWaitingSince ?? now : null;
    }

    // --- Uygulama güncellemesi ---

    /// <summary>GitHub'da daha yeni sürüm varsa numarası.</summary>
    public string? UpdateVersion { get => updateVersion; private set => Set(ref updateVersion, value); }
    public bool Updating { get => updating; private set => Set(ref updating, value); }
    public double UpdateProgress { get => updateProgress; private set => Set(ref updateProgress, value); }
    public string? UpdateError { get => updateError; private set => Set(ref updateError, value); }
    /// <summary>Kurulum dosyasıyla kurulduysa tek tıkla güncellenir; değilse sürüm sayfası açılır.</summary>
    public bool CanUpdateItself => services.Updater?.CanUpdateItself == true;

    /// <summary>Açılışta bir kez; ağ yoksa sessizce geçer.</summary>
    public async Task CheckForUpdateAsync()
    {
        if (services.Updater is not { } updater) return;
        try { UpdateVersion = await updater.CheckAsync(); }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException) { }
    }

    public async Task InstallUpdateAsync()
    {
        if (services.Updater is not { } updater || updating) return;
        if (!updater.CanUpdateItself)
        {
            OpenInBrowser(updater.DownloadPage);
            return;
        }
        Updating = true;
        UpdateError = null;
        try
        {
            // Çeviri sürüyorsa önce durur; uygulama güncellenip yeniden açılır.
            Stop();
            await updater.InstallAsync(new ImmediateProgress(value => post(() => UpdateProgress = value)));
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException
                                          or UnauthorizedAccessException)
        {
            UpdateError = error.Message;
        }
        finally
        {
            Updating = false;
        }
    }

    // --- Türkçe dublaj ---

    /// <summary>Bu derlemede dublaj var mı (ses motoru uygulamayla geliyor mu).</summary>
    public bool DubbingAvailable => services.Dubbing is not null || services.FastDubbing is not null;
    public bool FastDubbingAvailable => services.FastDubbing is not null;
    /// <summary>Ayarlarda seçili motor; hızlı ses yoksa doğal sese düşer.</summary>
    private IDubbingModel? ActiveDubbing =>
        settings.Dubbing.Engine == DubbingEngine.Fast && services.FastDubbing is { } fast ? fast : services.Dubbing;
    public bool DubbingInstalled => ActiveDubbing?.IsInstalled == true;
    public long DubbingDownloadBytes => services.Dubbing?.DownloadBytes ?? 0;
    public bool DubbingDownloading { get => dubbingDownloading; private set => Set(ref dubbingDownloading, value); }
    public double DubbingProgress { get => dubbingProgress; private set => Set(ref dubbingProgress, value); }
    public string? DubbingError { get => dubbingError; private set => Set(ref dubbingError, value); }

    /// <summary>Ses modelini indirir (ilk kullanımda bir kez, ~440 MB).</summary>
    public async Task DownloadDubbingAsync()
    {
        if (services.Dubbing is not { } model || dubbingDownloading || model.IsInstalled) return;
        DubbingDownloading = true;
        DubbingError = null;
        try
        {
            await Task.Run(() => model.DownloadAsync(new ImmediateProgress(value => post(() => DubbingProgress = value)), CancellationToken.None));
            if (settings.Dubbing.Enabled && isRunning) MakeDubber()?.Prepare();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or TaskCanceledException
                                          or UnauthorizedAccessException)
        {
            DubbingError = error.Message;
        }
        finally
        {
            DubbingDownloading = false;
            Changed(nameof(DubbingInstalled));
        }
    }

    /// <summary>Ayarlardaki "Dinle": sesi bilgisayardan çalar.</summary>
    public async Task PreviewVoiceAsync(DubbingVoice voice)
    {
        if (!DubbingInstalled) return;
        DubbingError = null;
        try { await StartServerAsync(); } catch (SocketException) { return; }
        MakeDubber()?.Preview(voice);
    }

    public void AssignVoice(DubbingVoice voice, string name)
    {
        var cast = settings.Dubbing.Cast.Copy();
        cast.Assign(voice, name);
        Settings = settings with { Dubbing = settings.Dubbing with { Cast = cast } };
    }

    private Dubber? MakeDubber()
    {
        if (dubber is not null) return dubber;
        if (ActiveDubbing is not { } model || services.Audio is not { } audio) return null;
        var made = new Dubber(model, audio, () => server, () => ServerPort, post)
        {
            Cast = settings.Dubbing.Cast.Copy(),
            Output = settings.Dubbing.Output,
        };
        made.CastChanged += cast => Settings = settings with { Dubbing = settings.Dubbing with { Cast = cast } };
        made.Failed += message => DubbingError = message;
        dubber = made;
        return made;
    }

    private void Speak(IReadOnlyList<SpokenLine> lines)
    {
        if (settings.TargetLanguage != "tr" || !settings.Dubbing.Enabled || !DubbingInstalled) return;
        MakeDubber()?.Speak(lines);
    }

    private void DubbingSettingsChanged(DubbingSettings old)
    {
        var now = settings.Dubbing;
        if (now.Engine != old.Engine)
        {
            // Motor değişti: eski dublaj kapanır, yenisi hazırlanır.
            StopDubber();
            Changed(nameof(DubbingInstalled));
            if (now.Enabled && isRunning && DubbingInstalled) MakeDubber()?.Prepare();
            return;
        }
        if (dubber is null)
        {
            if (now.Enabled && !old.Enabled && isRunning && DubbingInstalled) MakeDubber()?.Prepare();
            return;
        }
        // Dublajın kendi atadığı ses (CastChanged) zaten dublajda; kullanıcının seçimi kopyalanır.
        if (!ReferenceEquals(now.Cast, old.Cast)) dubber.Cast = now.Cast.Copy();
        if (now.Output != old.Output)
        {
            dubber.Stop();
            dubber.Output = now.Output;
        }
        if (!now.Enabled) StopDubber();
    }

    private void StopDubber()
    {
        if (dubber is not { } stopping) return;
        dubber = null;
        _ = stopping.DisposeAsync().AsTask();
    }

    private AppException Error(AppError error) => new(error, AppException.Describe(error, text));

    /// <summary>Değer değiştiyse yazar ve özelliği (ve ona bağlı olanları) bildirir.</summary>
    private bool Set<T>(ref T field, T value, string[]? also = null, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Changed([name, .. also ?? []]);
        return true;
    }

    private void Changed(params string[] names)
    {
        foreach (var name in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>Model eksikken ya da dil desteklenmezken kullanılan çevirmen: nedeni bildirir.</summary>
    private sealed class UnavailableTranslator(TranslatorStatus status) : ITextTranslator
    {
        public Task<string> TranslateAsync(string text, CancellationToken cancellationToken = default) => throw new TranslatorException(status);
    }

    /// <summary>İlerlemeyi bağlama yakalamadan doğrudan iletir (post zaten arayüze aktarır).</summary>
    private sealed class ImmediateProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}

/// <summary>Ek bölgenin tek seferlik çevirisinin sonucu.</summary>
public enum ExtraRegionOutcome { Shown, NoText, NotConfigured, NotRunning, Busy, TranslatorUnavailable, Failed }

/// <summary>"Ekranı çevir"in sonucu; <see cref="Cleared"/>: TV'deki çeviriler kaldırıldı ya da süren iş iptal edildi.</summary>
public enum ScreenOutcome { Shown, NoText, Cleared, NotRunning, TranslatorUnavailable, Failed }
