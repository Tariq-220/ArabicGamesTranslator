// SPDX-License-Identifier: AGPL-3.0-only

using GameTranslator.Core.Dubbing;

namespace GameTranslator.Core;

/// <summary>Kare → bölge → yazı tanıma → kararlılık → çeviri → TV.</summary>
/// <param name="clock">Milisaniye saati; testlerde sahtesi verilir.</param>
public sealed record OcrObservation(string Text,int Width,int Height,string? Error);

public sealed class SubtitlePipeline(ITextReader reader, ITextTranslator translator, ISubtitleSender sender,
    ReadScheduler? scheduler = null, Func<long>? clock = null)
{
    /// <summary>
    /// Satır ekrandan bundan uzun süre önce kalktıysa geç gelen çevirisi gösterilmez (sonraki sahnenin üstüne düşmesin).
    /// Yavaş çeviride (ücretsiz motor, zayıf işlemci) art arda gelen satırların çevirisi satır kalktıktan bir iki saniye
    /// sonra gelir; sınır 1 sn iken üç satırlık konuşmanın yalnız ilki görünüyordu.
    /// </summary>
    public const int LateResultMs = 2500;
    /// <summary>Çeviri sürerken sırada en çok bu kadar satır bekler; daha eskisi atlanır (kuyruk konuşma hızıyla büyümesin).</summary>
    public const int MaxWaiting = 2;
    public int PendingLineLimit { get; set; } = MaxWaiting;
    public bool DropOffscreenResults {get;set;}
    public bool ReviewedOnly {get;set;}
    public bool StackUp {get;set;}
    public bool CenterOnly {get;set;}
    public int MinimumDisplayMs {get;set;}
    public bool KeepRapidReplies {get;set;}
    public bool ExpireWhenSourceGone {get;set;}
    public string DisplayText {get;private set;}="";
    public int DisplayDurationMs {get;private set;}
    public event Action? CaptionCleared;
    public event Action? CaptionRenewed;
    private long lastPresentedAt=long.MinValue/2;
    private long lastRenewedAt=long.MinValue/2;
    private int SourceLeaseMs=>Math.Clamp(MissingTextMs+900,1800,2500);
    public int MissingTextMs {get=>stabilizer.MissingTextMs;set=>stabilizer.MissingTextMs=Math.Clamp(value,50,5000);}
    public int MinimumStableMs {get=>stabilizer.MinimumStableMs;set=>stabilizer.MinimumStableMs=Math.Max(0,value); }
    /// <summary>
    /// Paketler açıkken bozuk okunan (OCR izi taşıyan) ve pakette bulunmayan satır en çok bu kadar bekletilir: aynı
    /// satırın düzgün okuması gelirse paketteki Türkçesi gösterilir, gelmezse satır her zamanki gibi çevrilir.
    /// GTA V'te bozuk okumaların yarısında düzgün okuma bir saniye içinde geliyordu.
    /// </summary>
    public const int PackWaitMs = 800;
    /// <summary>Bekleme süresi (0: beklenmez); testler değiştirir.</summary>
    public int PackWait { get; set; } = PackWaitMs;
    /// <summary>
    /// Temiz okunan ama pakette bulunmayan satırın bekleme süresi (0: beklenmez). GTA V'te kalan yanlış çevirilerin çoğu
    /// satırın yarısının okunmasındandı ("hijacked.", "the at?"); yarım okuma sözlükçe temizdir ama pakette yoktur.
    /// Pakette hiç olmayan satır da en çok bu kadar gecikir.
    /// </summary>
    public const int CleanWaitMs = 300;
    public int CleanWait { get; set; } = CleanWaitMs;
    /// <summary>Okuma bozuk mu (bekletilecek mi); uygulama yazım denetimiyle daha iyisini verebilir.</summary>
    public Func<string, bool> LooksMisread { get; set; } = text => PackFuzzy.Damaged(text) || (ExtraMisreadCheck?.Invoke(text) ?? false);
    /// <summary>Uygulamanın verdiği ek bozuk okuma ölçüsü (Windows'ta yazım denetimi); yoksa yalnız OCR izi kuralı.</summary>
    public static Func<string, bool>? ExtraMisreadCheck { get; set; }
    /// <summary>
    /// Okumanın puanı (yüksek: daha çok gerçek sözcük, daha uzun). Bekleme süresince aynı satırın okumalarından en iyisi
    /// seçilir. Uygulama sözlük puanı verebilir (<see cref="ExtraReadingScore"/>); yoksa <see cref="OcrNoise.Score"/>.
    /// </summary>
    public Func<string, int> ReadingScore { get; set; } = text => (ExtraReadingScore ?? OcrNoise.Score)(text);
    public static Func<string, int>? ExtraReadingScore { get; set; }
    /// <summary>Çevrilen satırın daha iyi olmayan yeniden okuması bu süre içinde yeni satır sayılmaz.</summary>
    public const int RereadWithinMs = 4000;
    private const int RememberedPairs = 8;
    /// <summary>
    /// Bekletilen okuma (kaynak, yer, bekletilmeye başlandığı an, en çok bekleme, puanı, ilk okunduğu kare). Ölçümlerde
    /// gecikme satırın ilk okunduğu kareden sayılır; bekleme de gecikmeye girer.
    /// </summary>
    private (string Source, TextBox? Box, long Since, int Wait, int Score, ReadInfo? Read)? held;
    /// <summary>Son çevrilen (motora ya da pakete giden) okuma, puanı ve zamanı.</summary>
    private (string Source, int Score, long At)? lastSent;

    private readonly object gate = new();
    private readonly Func<long> now = clock ?? DefaultClock;
    /// <summary>Varsayılanı her kareyi okur; uygulama gereksiz okumaları atlayan planı verir.</summary>
    private readonly ReadScheduler schedule = scheduler ?? ReadScheduler.Always();
    private readonly SubtitleStabilizer stabilizer = new(clock: clock ?? DefaultClock, cleanFastPathOnly: translator.Prefetches);
    /// <summary>En son önceden çevirisi başlatılan okuma; aynı metin her karede yeniden istenmez.</summary>
    private string lastPrefetched = "";
    private string failedOutputSource="";
    private int failedOutputCount;
    /// <summary>
    /// Her çeviri isteği sıra numarası alır. Aynı anda yalnız bir çeviri sürer, en çok <see cref="MaxWaiting"/> satır sırada
    /// bekler: hızlı konuşmada satırlar sırayla çevrilir, kuyruk konuşma hızıyla büyümez. Bekleyen satırın uzamış ya da
    /// düzelmiş okuması gelirse eskisi sıradan çıkar.
    /// </summary>
    private int lastRequested;
    private int lastShown;
    private Request? inFlight;
    private readonly List<Request> waiting = [];
    private CancellationTokenSource? inFlightCancel;
    private Task pump = Task.CompletedTask;
    /// <summary>Şu an oyun ekranında duran satırın numarası (bölge boşalınca null).</summary>
    private int? lineOnScreen;
    /// <summary>Son çevrilen satırlar (kaynak → çeviri; zaten hedef dildeyse null). Geri gelen satır bunlardan yeniden gösterilir.</summary>
    private readonly List<(int Number, string Source, string? Translation)> pairs = [];
    /// <summary>Okuma durdurulunca artar; önceki oturumdan dönen çeviriler gösterilmez.</summary>
    private int session;
    /// <summary>Son okunan satırlar; kare değişmediyse yeniden okunmaz, bunlar kullanılır.</summary>
    private Reading lastReading = Reading.Empty;
    /// <summary>Oturumun (hat kurulunca ya da sıfırlanınca) başladığı an; ilk karenin ne kadar sonra geldiği günlüğe yazılır.</summary>
    private long sessionStart = (clock ?? DefaultClock)();
    private bool sawFrame;
    private bool sawText;
    private StabilizerNote? lastNote;
    /// <summary>Son gerçek okumanın süresi (ms); kare değişmediği için yeniden okunmayınca bu kullanılır.</summary>
    private int? lastReadMs;
    private long lastDialogueRecoveryAt=long.MinValue/2;
    /// <summary>Son işlenen karenin okuma bilgisi; o karede doğrulanan satırın isteğine eklenir (ölçümler için).</summary>
    private ReadInfo? currentRead;
    private string firstObservedSource="";
    private long firstObservedAt,lastObservedAt;

    private static long DefaultClock() => Environment.TickCount64;

    /// <summary>Satırın okunduğu kare: geliş anı, okumanın süresi ve yazı tanımanın güveni (0–1).</summary>
    private readonly record struct ReadInfo(long CapturedAt, int? OcrMs, double? Confidence,long? FirstObservedAt=null,int? CaptureMs=null,string? CaptureBackend=null);

    private sealed class Request(int number, string source, TextBox? box, int session)
    {
        public int Number { get; } = number;
        public string Source { get; } = source;
        public TextBox? Box { get; } = box;
        public int Session { get; } = session;
        /// <summary>Satırın ekrandan kalktığı an (hâlâ ekrandaysa null).</summary>
        public long? LeftAt { get; set; }
        /// <summary>Yerine aynı cümlenin uzamış okuması geldi (daktilo efekti); çevirisi gösterilmez.</summary>
        public bool Superseded { get; set; }
        /// <summary>Satırın okunduğu kare (ölçümler için).</summary>
        public ReadInfo Read { get; init; }
        public long QueuedAt {get;init;}
        public long? QualityHoldStartedAt {get;init;}
    }

    /// <summary>Süren ve sırada bekleyen istekler.</summary>
    private IEnumerable<Request> Requests => inFlight is null ? waiting : waiting.Prepend(inFlight);

    public (string Source, string Translation)? LastPair { get; private set; }
    /// <summary>Son gösterilen çevirinin oyundaki altyazısının karedeki yeri.</summary>
    public TextBox? LastBox { get; private set; }
    public TranslatorStatus? LastError { get; private set; }
    public event Action<OcrObservation>? OcrObserved;
    private string lastOcrState="";private long lastOcrAt=long.MinValue/2;

    /// <summary>Yeni çeviri gösterilince çağrılır (kaynak, çeviri).</summary>
    public event Action<string, string>? PairShown;
    public event Action<string,string>? PairRestored;
    /// <summary>TV'ye giden her yeni satırın ölçümleri; <see cref="PairShown"/>'dan hemen önce çağrılır.</summary>
    public event Action<LineMetrics>? MetricsReady;
    /// <summary>TV'ye giden son satırın ölçümleri (henüz satır gitmediyse null).</summary>
    public LineMetrics? LastMetrics { get; private set; }
    /// <summary>TV'ye giden her yeni altyazının seslendirilecek cümleleri (dublaj).</summary>
    public event Action<IReadOnlyList<SpokenLine>>? SpeechReady;
    /// <summary>Her çeviri denemesinden sonra çağrılır (başarılıysa null).</summary>
    public event Action<TranslatorStatus?>? TranslationResult;
    public event Action<string,string>? LineDiscarded;

    /// <summary>
    /// Oyun paketi: kararlı satırın hazır Türkçesi (yoksa null). Çeviri motorundan ve önbellekten önce bakılır; bulunursa
    /// motor hiç çağrılmaz ve çeviri beklemeden gösterilir. Uygulama paketler açıkken verir.
    /// </summary>
    public Func<string, PackMatch?>? PackLookup { get; set; }
    /// <summary>Hiçbir pakette bulunmayan kararlı satır (ortak havuz için).</summary>
    public event Action<string>? PackMissed;
    /// <summary>Son gösterilen çevirinin nereden geldiği: "paket" ya da "motor" (günlük ve sayım için).</summary>
    public string? LastOrigin { get; private set; }
    /// <summary>Bu hatta paketten gelen satır sayısı.</summary>
    public int PackHits { get; private set; }

    /// <summary>
    /// Altyazı günlüğü (<see cref="SubtitleLog"/>): ilk kare, okunan her kararlı satır ve akıbeti (paket, önbellek, çeviri,
    /// geç kaldı, atıldı), çöp sayılıp bırakılan ve yok sayılan yeniden okumalar. Kararları değiştirmez; hızlı dönmeli
    /// (kilit tutulurken çağrılır).
    /// </summary>
    public Func<string,string>? SourceFilter { get; set; }
    public Func<Reading,TextBox,Reading>? ReadingFilter { get; set; }
    /// <summary>Physical phone/message ownership; cancel its pending dialogue copy as soon as identified.</summary>
    public Func<Reading,TextBox,Reading>? OwnedTextFilter {get;set;}
    public bool GuardDamagedRereads {get;set;}
    private Reading observed=Reading.Empty;
    private TextBox observedArea;
    public bool IsDialogueFragment(string text,TextBox box){lock(gate){foreach(var line in observed.Lines){if(line.Box is not {} local)continue;var b=local.PlacedIn(observedArea);var overlap=Math.Max(0,Math.Min(box.Right,b.Right)-Math.Max(box.Left,b.Left))*Math.Max(0,Math.Min(box.Bottom,b.Bottom)-Math.Max(box.Top,b.Top));var size=Math.Max(.000001,(box.Right-box.Left)*(box.Bottom-box.Top));if(overlap/size<.35)continue;var x=TextMatch.Normalize(text);var y=TextMatch.Normalize(line.Text);if(x.Length>=6&&(y.Contains(x,StringComparison.Ordinal)||x.Contains(y,StringComparison.Ordinal)||TextMatch.IsSimilar(x,y,.90)))return true;}return false;}}
    public bool DialogueBlockOnly {get;set;}=true;
    public Func<string,string?>? ReviewedLookup {get;set;}
    public Func<string,string?>? SavedLookup {get;set;}
    private readonly RereadGuard rereadGuard=new();
    private readonly SpeakerReadingContinuity speakerContinuity=new();
    private string lastContinuityDiagnostic="";private long lastContinuityAt=long.MinValue/2;
    private void TraceContinuity(string source,string reason){var key=reason+"|"+source;if(key==lastContinuityDiagnostic&&now()-lastContinuityAt<5000)return;lastContinuityDiagnostic=key;lastContinuityAt=now();LineDiscarded?.Invoke(source,reason);}
    public Action<string>? Log { get; set; }
    /// <summary>Paket isabetinde satırın geldiği paket (günlük için; bilinmiyorsa null).</summary>
    public Func<string?>? PackName { get; set; }

    private void Write(string message) => Log?.Invoke(message);

    private void Write(Request request, string message) => Log?.Invoke($"#{request.Number} {message}");

    /// <summary>Okuma çeviriyi beklemez; böylece çeviri sürerken gelen satırlar da yakalanır.</summary>
    /// <param name="capturedAt">Karenin geldiği an (aynı saatle); verilmezse şimdi. Gecikme bu andan ölçülür.</param>
    public async Task ProcessAsync(Frame frame, CropRegion region, long? capturedAt = null)
    {
        var anchorRegion=region;
        if(StackUp)region=region with{Top=Math.Max(0,region.Top-.22)};
        var captured = capturedAt ?? now();
        lock (gate)
        {
            if (!sawFrame)
            {
                sawFrame = true;
                Write($"ilk kare: oturum başından {now() - sessionStart} ms sonra");
            }
        }
        // Yazı tanıma uzun sürebilir; çağıranı (arayüzü) bekletmemek için iş parçacığı havuzunda yapılır.
        string? ocrFailure=null;
        var (raw, ocrMs) = await Task.Run(() =>
        {
            try
            {
                var area = RegionCropper.Crop(frame, region);
                ReadPlan plan;
                lock (gate)
                {
                    plan = schedule.Plan(RegionCropper.Signature(area));
                    if (plan.Reuse) return (lastReading, lastReadMs);
                }
                var readStarted = now();
                var read = reader.ReadLines(area, plan.Deep);
                var bounds=new TextBox(region.Left,region.Top,region.Right,region.Bottom);
                // OCR may return only moving HUD text, not an empty image. Give
                // the actual dialogue one bounded second chance in that case.
                if(DialogueBlockOnly&&GuardDamagedRereads&&region.Bottom-region.Top<=.65&&
                    area.Width>=80&&area.Height>=40&&DialogueReadRecovery.NeedsRecovery(read,bounds)&&now()-lastDialogueRecoveryAt>=220){
                    lastDialogueRecoveryAt=now();
                    var recovered=DialogueReadRecovery.ReadFocused(reader,area,bounds);
                    if(DialogueReadRecovery.Credible(recovered,bounds))read=recovered;
                }
                var readMs = (int)Math.Clamp(now() - readStarted, 0, int.MaxValue);
                lock (gate)
                {
                    schedule.Record(read.Text);
                    lastReading = read;
                    lastReadMs = readMs;
                }
                return (read, (int?)readMs);
            }
            catch(Exception error) { ocrFailure=error.GetType().Name+"/0x"+error.HResult.ToString("X8");return (Reading.Empty, (int?)null); }
        });
        // Kumanda ipuçları ("R2 Swing") altyazı değildir; çevrilmez, yeri de altyazının yerine katılmaz.
        // Yazı tanımanın uydurduğu sözcük çöpleri ("ou$3e") de çevirmene gitmez.
        // Alandaki menü ve köşe göstergeleri de altyazı değildir; yalnız altyazı bloğu çevrilir ve kutusu ona göre olur.
        string diagnostic=(ocrFailure??"")+"|"+raw.Text;
        if(diagnostic!=lastOcrState||now()-lastOcrAt>=5000){lastOcrState=diagnostic;lastOcrAt=now();OcrObserved?.Invoke(new(raw.Text,frame.Width,frame.Height,ocrFailure));}
        var area = new TextBox(region.Left, region.Top, region.Right, region.Bottom);
        // Classify ownership on all OCR rows before a game profile picks the winning
        // dialogue block. Otherwise a named phone row can win and hide genuine dialogue.
        var filtered=DialogueBlockOnly ? DialoguePlateEvidence.WithoutPlates(raw,frame,area) : raw;
        if(DialogueBlockOnly&&GuardDamagedRereads)filtered=DialogueReadRecovery.Prune(filtered,area);
        if(OwnedTextFilter is {} ownerFilter){
            var before=filtered;filtered=ownerFilter(filtered,area);
            var excluded=before.Lines.Where(l=>!filtered.Lines.Contains(l)).Select(l=>TextMatch.Normalize(l.Text)).Where(s=>s.Length>=6).ToHashSet(StringComparer.Ordinal);
            if(excluded.Count>0)lock(gate){
                bool Owned(string source)=>source.Split('\n').Any(row=>excluded.Contains(TextMatch.Normalize(row)));
                if(held is {} candidate&&Owned(candidate.Source)){
                    held=null;
                    LineDiscarded?.Invoke(candidate.Source,"owned_by_message_area");
                }
                foreach(var request in Requests.Where(r=>Owned(r.Source)).ToArray()){
                    request.Superseded=true;LineDiscarded?.Invoke(request.Source,"owned_by_message_area");
                    if(request==inFlight)inFlightCancel?.Cancel();
                }
                waiting.RemoveAll(r=>r.Superseded);pairs.RemoveAll(p=>Owned(p.Source));
                if(LastPair is {} shown&&Owned(shown.Source)&&DisplayText.Length>0)ClearCaption();
            }
        }
        filtered=ReadingFilter?.Invoke(filtered,area)??filtered;
        if(DialogueBlockOnly)filtered=SpeakerMerge.AttachStandaloneLabels(filtered);
        var reading = DialogueBlockOnly?filtered.WithoutButtonPrompts().WithoutOcrNoise().SubtitleBlock(area):filtered.WithoutOcrNoise();

        if(StackUp&&reading.Box is {} anchored&&anchored.PlacedIn(area).Bottom<anchorRegion.Top)reading=Reading.Empty;
        if(CenterOnly&&reading.Box is {} middle&&Math.Abs((middle.PlacedIn(area).Left+middle.PlacedIn(area).Right)/2-.5)>.18)reading=Reading.Empty;
        if(sender is ISubtitleCoverSender cover&&reading.Box is {} coverBox&&!string.IsNullOrWhiteSpace(reading.Text))cover.Cover(reading.Text,coverBox.PlacedIn(area));
        if(SourceFilter is { } filter)reading=new Reading(reading.Lines.Select(line=>line with {Text=filter(line.Text)}));
        if(GuardDamagedRereads&&DialogueBlockOnly){lock(gate){var source=reading.Text;var repaired=speakerContinuity.Filter(source,now());if(repaired!=source){var rows=repaired.Split('\n');reading=new Reading(reading.Lines.Select((line,index)=>line with{Text=rows[index]}));TraceContinuity(source,"repaired_speaker_ocr");}}}
        lock(gate){observed=reading;observedArea=area;}
        RenewVisibleSource(reading.Text);
        Action? after = null;
        Action? flushed = null;
        lock (gate)
        {
            if (!sawText && reading.Text.Trim().Length > 0)
            {
                sawText = true;
                Write($"ilk yazı: oturum başından {now() - sessionStart} ms sonra {SubtitleLog.Excerpt(reading.Text)}");
            }
            var observedKey=TextMatch.Normalize(reading.Text)+(reading.Text.Contains('?')?"?":"");
            if(observedKey.Length==0||observedKey!=firstObservedSource||captured-lastObservedAt>1500||captured<lastObservedAt){firstObservedSource=observedKey;firstObservedAt=captured;}
            lastObservedAt=captured;
            currentRead = new ReadInfo(captured, ocrMs, reading.Confidence,firstObservedAt,frame.CaptureMs,frame.CaptureBackend);
            var guardedText=GuardDamagedRereads?rereadGuard.Filter(reading.Text,now()):reading.Text;
            if(GuardDamagedRereads&&guardedText!=reading.Text)return;
            var action = stabilizer.Feed(guardedText,captured);
            // Ekranda duran kötü yeniden okuma her karede not edilir; günlüğe bir kez yazılır.
            if (stabilizer.Note is { } note && note != lastNote)
            {
                lastNote = note;
                Write(note.Kind == StabilizerNoteKind.WorseReread
                    ? $"yeniden-okuma: {SubtitleLog.Excerpt(note.Text)} gösterilenden kötü, yok sayıldı"
                    : $"çöp: {SubtitleLog.Excerpt(note.Text)} kararlı olmadan kalktı, gönderilmedi");
            }
            var box = reading.Box?.PlacedIn(area);if(DialogueBlockOnly)box=box?.CenteredOnScreen();
            // Satır henüz doğrulanmadı: çevirisi şimdiden başlasın, doğrulanınca beklemeden gösterilsin.
            if (action.Kind == StabilizerKind.None && translator.Prefetches && reading.Text.Trim() is { Length: >= 6 } early && early != lastPrefetched)
            {
                lastPrefetched = early;
                translator.Prefetch(early);
            }
            if (held is { } waiting)
            {
                if (action.Kind == StabilizerKind.Translate)
                {
                    // Bozuk ve yarım okumaların her biri kararlayıcıya yeni satır gibi görünür.
                    var source = action.Text!;
                    var wait = Math.Max(waiting.Wait, WaitFor(source));
                    if (PackLookup?.Invoke(source) is not null)
                    {
                        // Pakette bulundu: bekleyen (bozuk/yarım) okuma çevrilmez, bu okuma her zamanki yoldan gider.
                        held = null;
                        Write($"bekleyen atıldı: {SubtitleLog.Excerpt(waiting.Source)} yerine paketteki satır geldi");
                    }
                    else if ((IsRereadOf(source, waiting.Source) || IsRereadOf(waiting.Source, source)) && now() - waiting.Since < wait)
                    {
                        // Aynı satırın başka bir okuması: daha iyisi tutulur, süre baştan başlamaz.
                        var score = ReadingScore(source);
                        if (score > waiting.Score)
                        {
                            var merged = KeepMissingLines(source, waiting.Source);
                            held = (merged, box ?? waiting.Box, waiting.Since, wait, ReadingScore(merged), waiting.Read);
                        }
                        action = StabilizerAction.None;
                        LineLeft();
                    }
                    else if (LooksMisread(waiting.Source))
                    {
                        // Bekleyen bozuk okumaydı ve yerine başka bir okuma geldi: bozuk okuma çevrilmez.
                        held = null;
                        Write($"bozuk okuma atıldı: {SubtitleLog.Excerpt(waiting.Source)} yerine başka satır geldi");
                    }
                    else if (LooksMisread(source) && now() - waiting.Since < waiting.Wait)
                    {
                        // Araya giren bozuk ve ilgisiz okuma ("Go to" beklerken "Bluffe") bekleyeni bozmaz; yok sayılır.
                        action = StabilizerAction.None;
                    }
                    else
                    {
                        // Bekleyen temiz bir satırdı, yerine başka satır geldi: önce o çevrilir.
                        held = null;
                        flushed = Enqueue(waiting.Source, waiting.Box, waiting.Read, waiting.Since);
                    }
                }
                else if (action.Kind != StabilizerKind.None)
                {
                    // Bölge boşaldı ya da eski satır geri geldi: bekleyen temiz satır her zamanki gibi çevrilir; bozuk
                    // okuma ("Bluffe") çevrilmez.
                    held = null;
                    if (!LooksMisread(waiting.Source)) flushed = Enqueue(waiting.Source, waiting.Box, waiting.Read, waiting.Since);
                    else Write($"bozuk okuma atıldı: {SubtitleLog.Excerpt(waiting.Source)} beklerken kalktı");
                }
                else if (reading.Text.Trim().Length >= 3 && PackLookup?.Invoke(reading.Text) is { } packed)
                {
                    // Aynı satır bu kez düzgün okundu: paketteki Türkçesi gösterilir, bozuk okuma çevrilmez.
                    held = null;
                    var request = new Request(++lastRequested, reading.Text.Trim(), box ?? waiting.Box, session)
                        { Read = waiting.Read ?? currentRead ?? new ReadInfo(now(), null, null),QueuedAt=now(),QualityHoldStartedAt=waiting.Since };
                    lineOnScreen = request.Number;
                    after = ShowPacked(request, packed);
                }
                else
                {
                    // Kararlayıcı aynı satır saydı; okuma daha iyiyse (ör. yarım okumanın tamamı) o tutulur.
                    var text = reading.Text.Trim();
                    if (text.Length >= 3 && Related(text, waiting.Source) && ReadingScore(text) > waiting.Score)
                    {
                        var merged = KeepMissingLines(text, waiting.Source);
                        held = waiting = (merged, box ?? waiting.Box, waiting.Since, waiting.Wait, ReadingScore(merged), waiting.Read);
                    }
                    if (now() - waiting.Since >= waiting.Wait)
                    {
                        held = null;
                        after = Enqueue(waiting.Source, waiting.Box, waiting.Read, waiting.Since);
                    }
                }
            }
            switch (action.Kind)
            {
                case StabilizerKind.Clear:
                    LineLeft();
                    if(ExpireWhenSourceGone){foreach(var request in Requests)request.Superseded=true;this.waiting.Clear();inFlightCancel?.Cancel();}
                    ClearCaption();
                    break;
                case StabilizerKind.Translate:
                    LineLeft();
                    after = TranslateOrHold(action.Text!, box);
                    break;
                case StabilizerKind.Restore:
                    LineLeft();
                    after = Restore(action.Text!, box);
                    break;
            }
            // A queued reply can stay unchanged for seconds, so Enqueue may
            // never run again when the older provider request crosses its
            // existing display deadline. Reclaim only a now-unshowable slot.
            if (inFlight is { } active && this.waiting.Any(reply =>
                reply.Session == session && !reply.Superseded && !IsExpired(reply, now())))
                CancelUnshowableRequest(active);
        }
        // Olaylar kilidin dışında çağrılır.
        flushed?.Invoke();
        after?.Invoke();
    }

    /// <summary>
    /// Paketler açıkken bozuk okunan ve pakette bulunmayan satır hemen çevrilmez, <see cref="PackWaitMs"/> kadar
    /// bekletilir; temiz okunan ya da pakette bulunan satır her zamanki yoldan gider.
    /// </summary>
    private Action? TranslateOrHold(string source, TextBox? box)
    {
        // Yeniden okuma denetimi gecikme eklemez; bekleme süreleri 0 olsa da çalışır.
        var enabled = PackLookup is not null || HoldWithoutPacks;
        if (!enabled || PackLookup?.Invoke(source) is not null) return Enqueue(source, box);
        // Az önce çevrilen satırın daha iyi olmayan yeniden okuması yeni satır değildir (TV'de üst üste binmesin).
        // Tam cümle gibi görünen gürültülü okuma da ("Yeah? Dihnnr.") buna dahildir; bu yüzden beklemeden önce bakılır.
        if (lastSent is { } last && now() - last.At < RereadWithinMs && AllLinesCovered(source, last.Source) && ReadingScore(source) <= last.Score)
        {
            lastSent = last with { At = now() };
            Write($"yeniden-okuma: {SubtitleLog.Excerpt(source)} az önce çevrilenden iyi değil, yok sayıldı");
            return null;
        }
        var wait = WaitFor(source);
        if (wait <= 0) return Enqueue(source, box);
        held = (source, box, now(), wait, ReadingScore(source), currentRead);
        Write($"bekletiliyor (en çok {wait} ms): {SubtitleLog.Excerpt(source)}");
        return null;
    }

    /// <summary>
    /// Pakette bulunmayan okumanın bekleme süresi: bozuksa <see cref="PackWait"/>; temiz ama yarım olabilecekse
    /// (küçük harfle başlıyor ya da cümle sonu işareti yok: "Get Franklin close to the") <see cref="CleanWait"/>;
    /// temiz ve tam cümleyse beklenmez (gecikme olmasın).
    /// </summary>
    private int WaitFor(string source)
    {
        if (PackLookup is null && !HoldWithoutPacks) return 0;
        if (LooksMisread(source)) return Math.Max(0, PackWait);
        return LooksComplete(source) ? 0 : Math.Max(0, CleanWait);
    }

    /// <summary>
    /// Okumanın her satırı az önce çevrilenin (aynı ya da yeniden okunmuş) bir satırı mı. İki kişi konuşurken
    /// "He's a bum!" ardından "He's a bum! / Oh my God!" gelirse ikinci satır yenidir; okuma tekrar sayılmaz.
    /// </summary>
    private bool AllLinesCovered(string reading, string previous)
    {
        var lines = reading.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        return lines.Count > 0 && lines.All(line => Covered(line, previous));
    }

    private bool Covered(string line, string previous)
    {
        var norm = TextMatch.Normalize(line);
        if (norm.Length == 0) return true;
        var flatPrevious = previous.Replace('\n', ' ');
        if (IsRereadOf(line, flatPrevious)) return true;
        return previous.Split('\n').Any(old => TextMatch.Normalize(old) == norm || IsRereadOf(line, old));
    }

    /// <summary>
    /// Daha iyi okuma bekleyenin yerine geçerken bekleyende olup yenisinde olmayan temiz satırlar korunur (iki satırlı
    /// altyazının ikinci satırı bir okumada çıkıp ötekinde kaçabiliyor: "I don't give a shit!").
    /// </summary>
    private string KeepMissingLines(string better, string older)
    {
        var extra = older.Split('\n').Select(line => line.Trim())
            .Where(line => line.Length > 0 && !LooksMisread(line) && !Covered(line, better))
            .ToList();
        return extra.Count == 0 ? better : better.TrimEnd() + "\n" + string.Join('\n', extra);
    }

    /// <summary><paramref name="x"/> sözcükleri <paramref name="y"/>'de aynı sırada geçiyor ama bitişik bir parça değil.</summary>
    private static bool IsGappedSubsequence(string[] x, string[] y)
    {
        int i = 0, firstMatch = -1, lastMatch = -1;
        for (var j = 0; j < y.Length && i < x.Length; j++)
        {
            if (y[j] != x[i]) continue;
            if (firstMatch < 0) firstMatch = j;
            lastMatch = j;
            i++;
        }
        return i == x.Length && lastMatch - firstMatch + 1 > x.Length;
    }

    /// <summary>Her satırı büyük harfle başlayıp nokta, soru, ünlem ya da üç noktayla biten okuma.</summary>
    internal static bool LooksComplete(string text)
    {
        var lines = text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        return lines.Count > 0 && lines.All(line =>
            line.FirstOrDefault(char.IsLetter) is var first && char.IsUpper(first) && SubtitleStabilizer.EndsSentence(line));
    }

    /// <summary>
    /// <paramref name="newer"/>, <paramref name="older"/>'ın yeniden okuması mı: biri bozuksa ortak sözcükler yeter
    /// (<see cref="Related"/>); ikisi de temizse yeni okuma eskinin kesilmiş bir parçası olmalı ve cümle sonu işareti
    /// taşımamalı ("Get Franklin close to the"). "I swear to God, you kill me!" ardından gelen "You kill me!" ayrı satırdır.
    /// </summary>
    private bool IsRereadOf(string newer, string older)
    {
        if(TextMatch.DifferentSpeakers(newer,older)||TextMatch.MeaningChanged(newer,older))return false;
        // Harf harf çok benzeyen, aynı sayıda sözcüklü okuma aynı satırın gürültülü hâlidir ("Yeah? Damme" /
        // "Yeäh? Damn." / "Yeah? Damn."): sözlük büyük harfli bozuk sözcüğü özel ad sanabiliyor.
        var normNewer = TextMatch.Normalize(newer);
        var normOlder = TextMatch.Normalize(older);
        var x = normNewer.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var y = normOlder.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (normNewer.Length >= 4 && x.Length == y.Length && TextMatch.IsSimilar(normNewer, normOlder, 0.75)) return true;
        // Aynı sayıda sözcük ve yalnız sözlükte olmayan sözcüklerde ayrışma ("Yeah? Dihnnr." / "Yeah? Damn."): bozuk tekrar.
        if (x.Length >= 2 && x.Length == y.Length)
        {
            var differing = Enumerable.Range(0, x.Length).Where(i => x[i] != y[i]).ToList();
            if (differing.Count >= 1 && differing.Count * 2 <= x.Length && differing.All(i => LooksMisread(x[i]))) return true;
        }
        if (LooksMisread(newer) || LooksMisread(older)) return Related(newer, older);
        if (x.Length == 0 || x.Length > y.Length) return false;
        // Aradan sözcük düşmüş okuma ("Go to Bluffs." / "Go to Pacific Bluffs."): sözcükler aynı sırada ama bitişik değil.
        if (x.Length >= 2 && x.Length < y.Length && IsGappedSubsequence(x, y)) return true;
        // Soldan kesik okuma küçük harfle ya da harf olmayan bir işaretle başlar ("can always buy another boat.",
        // "prick!"); büyük harfle başlayan ayrı satır ("You kill me!") yeniden okuma sayılmaz.
        var startsLower = newer.TrimStart().FirstOrDefault() is var head && !char.IsUpper(head);
        if (SubtitleStabilizer.EndsSentence(newer) && !(startsLower && x.Length < y.Length)) return false;
        for (var start = 0; start + x.Length <= y.Length; start++)
            if (y.AsSpan(start, x.Length).SequenceEqual(x)) return true;
        return false;
    }

    /// <summary>
    /// Paketler kapalıyken (ya da paketi olmayan oyunda) da okumalar bekletilip en iyisi seçilsin mi. Varsayılanı
    /// <see cref="DefaultHoldWithoutPacks"/>; Windows uygulaması yazım denetimi varken açar.
    /// </summary>
    public bool HoldWithoutPacks { get; set; } = DefaultHoldWithoutPacks;
    public static bool DefaultHoldWithoutPacks { get; set; }

    /// <summary>
    /// İki okuma aynı altyazının okunuşları mı: ortak sözcükler kısa olanın en az yarısı (iki sözcükten kısa satırlarda
    /// biri ötekini içermeli). "And you watch your language!" / "r guage! fair!" ilgisizdir (bozuk okuma ayrıca elenir).
    /// </summary>
    internal static bool Related(string a, string b)
    {
        var x = TextMatch.Normalize(a).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var y = TextMatch.Normalize(b).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (x.Count == 0 || y.Count == 0) return false;
        var remaining = new List<string>(y);
        var shared = x.Count(word => remaining.Remove(word));
        var shorter = Math.Min(x.Count, y.Count);
        return shorter <= 1 ? shared >= 1 : shared >= 2 && shared * 2 >= shorter;
    }

    /// <summary>Ekrandaki satır kalktı (ya da yerine başkası geldi); çevirisi sürüyorsa ne zaman kalktığı not edilir.</summary>
    private void LineLeft()
    {
        if (lineOnScreen is not { } number) return;
        var time = now();
        foreach (var request in Requests)
            if (request.Number == number) request.LeftAt ??= time;
        lineOnScreen = null;
    }

    /// <returns>Kilit bırakıldıktan sonra çağrılacak olaylar (paketten gelen satır).</returns>
    private Action? Enqueue(string source, TextBox? box, ReadInfo? read = null, long? qualityHoldStartedAt = null)
    {
        // A label appearing/disappearing does not make an exact body a second
        // utterance. Reuse an active request or the still-visible recent result;
        // failed/cleared requests remain retryable and later repetitions are new.
        if(GuardDamagedRereads&&DialogueBlockOnly){
            var same=Requests.FirstOrDefault(r=>!r.Superseded&&DialogueIdentity.SameUtterance(source,r.Source));
            if(same is not null){same.LeftAt=null;lineOnScreen=same.Number;TraceContinuity(source,"reused_identical_dialogue_request");return null;}
            if(DisplayText.Length>0&&LastPair is {} visible&&now()-Math.Max(lastPresentedAt,lastRenewedAt)<=1500&&DialogueIdentity.SameUtterance(source,visible.Source)){
                lineOnScreen=lastShown;lastSent=(source,ReadingScore(source),now());TraceContinuity(source,"kept_identical_visible_dialogue");return null;
            }
        }
        var request = new Request(++lastRequested, source, box, session) { Read = read ?? currentRead ?? new ReadInfo(now(), null, null),QueuedAt=now(),QualityHoldStartedAt=qualityHoldStartedAt };
        lineOnScreen = request.Number;
        lastSent = (source, ReadingScore(source), now());
        if(ReviewedLookup?.Invoke(source) is { } reviewed)return ShowPacked(request,new PackMatch(reviewed,[]));
        if (PackLookup?.Invoke(source) is { } packed) return ShowPacked(request, packed);
        if(ReviewedOnly){LineDiscarded?.Invoke(source,"reviewed_only_no_match");return null;}
        if(SavedLookup?.Invoke(source) is { } saved)return ShowPacked(request,new PackMatch(saved,[]),LineOrigin.Cache);
        var missed = PackMissed;
        if (inFlight is not { } current)
        {
            Write(request, $"{SubtitleLog.Excerpt(source)} → çeviriye");
            inFlight = request;
            var cancellation=new CancellationTokenSource();
            inFlightCancel=cancellation;
            pump = Task.Run(() => Pump(request,cancellation));
        }
        else
        {
            Write(request, $"{SubtitleLog.Excerpt(source)} → sırada (çeviri sürüyor: #{current.Number})");
            // Aynı cümlenin eski okuması sırada bekliyorsa çıkar; sıra dolduysa en eski bekleyen atlanır.
            foreach (var old in waiting.Where(w => TextMatch.IsRevision(source, w.Source)))
                Write(old, $"atıldı: yerine düzelmiş okuması geldi (#{request.Number})");
            waiting.RemoveAll(w => TextMatch.IsRevision(source, w.Source));
            waiting.Add(request);
            if (waiting.Count > Math.Max(1, PendingLineLimit))
            {
                foreach (var old in waiting.Take(waiting.Count - Math.Max(1, PendingLineLimit))){Write(old, "atıldı: sıra doldu");LineDiscarded?.Invoke(old.Source,"queue_full");}
                waiting.RemoveRange(0, waiting.Count - Math.Max(1, PendingLineLimit));
            }
            // Süren çeviri bu cümlenin yarım okumasınınsa (daktilo efekti) beklenmez: bırakılır, tamamı hemen çevrilir.
            // İptal en sonda: sıra iptalle aynı iş parçacığında ilerleyebilir, yeni satır o zaman sırada olmalı.
            CancelUnshowableRequest(current, request);
        }
        return missed is null ? null : () => missed(source);
    }

    private static bool IsExpired(Request request, long at) =>
        request.LeftAt is { } left && at - left > LateResultMs;

    private void CancelUnshowableRequest(Request current, Request? next = null)
    {
        if (current.Superseded || current.Session != session) return;
        // A saved/pack hit can advance lastShown while the provider is still
        // busy. A partial reading can also be replaced before its reply arrives.
        var grew = next is not null && TextMatch.IsGrowth(next.Source, current.Source);
        var alreadyShown = current.Number <= lastShown;
        var expired = IsExpired(current, now());
        if (!grew && !alreadyShown && !expired) return;
        var reason = grew ? "superseded_reading" : alreadyShown ? "newer_line_already_shown" : "expired_in_flight";
        current.Superseded = true;
        Write(current, $"atıldı: {reason}");
        inFlightCancel?.Cancel();
        LineDiscarded?.Invoke(current.Source, reason);
    }

    /// <summary>Satır az önce gösterilenin uzamış ya da düzelmiş okuması mı (TV yerine koyar, üstüne yığmaz).</summary>
    private bool RevisesShown(string source) => LastPair is { } shown && TextMatch.IsRevision(source, shown.Source);

    private void ClearCaption(){DisplayText="";sender.Clear();CaptionCleared?.Invoke();}
    private void RenewVisibleSource(string source)
    {
        bool renewed=false;
        lock(gate){
            if(!ExpireWhenSourceGone||DisplayText.Length==0||LastPair is not {} pair||now()-Math.Max(lastPresentedAt,lastRenewedAt)<500)return;
            var text=TextMatch.Normalize(source);var shown=TextMatch.Normalize(pair.Source);
            if(text.Length<2||!(DialogueBlockOnly&&DialogueIdentity.SameUtterance(source,pair.Source))&&(TextMatch.DifferentSpeakers(source,pair.Source)||!TextMatch.IsSimilar(text,shown,.94)))return;
            lastRenewedAt=now();DisplayDurationMs=SourceLeaseMs;
            sender.SendSubtitleWithLineHeight(DisplayText,SourceLeaseMs,LastBox,CaptionSizing.LineHeight(pair.Source,LastBox),replaces:true);
            renewed=true;
        }
        if(renewed)CaptionRenewed?.Invoke();
    }
    private string KeepVisibleTurns(string source,string translated)
    {
        if(!DialogueBlockOnly||DisplayText.Length==0||LastPair is not {} previous||
            now()-Math.Max(lastPresentedAt,lastRenewedAt)>1500)return translated;
        return DialogueTurnOverlap.PreserveVisibleArabic(source,translated,previous.Source,previous.Translation);
    }

    private void Present(string source,string translated,TextBox? box,int duration)
    {
        translated=ArabicGameNames.Dialogue(source,translated);
        var replaces=RevisesShown(source)||LastPair is {} last&&(TextMatch.Normalize(ArabicGameNames.Dialogue(last.Source,last.Translation))==TextMatch.Normalize(translated)||now()-lastPresentedAt<=1500&&(DialogueBlockOnly&&DialogueIdentity.SameUtterance(source,last.Source)||SpeakerReadingContinuity.CorrectsLabel(source,last.Source))||now()-lastPresentedAt<=2500&&DialogueTurnOverlap.SharesTurn(source,last.Source));
        // Keep at most the preceding reply. Never hold up inference to make a caption readable.
        DisplayText=KeepRapidReplies&&!replaces&&DisplayText.Length>0&&LastPair is {} previous&&now()-lastPresentedAt<MinimumDisplayMs
            ?ArabicGameNames.Dialogue(previous.Source,previous.Translation)+"\n"+translated:translated;
        if(ExpireWhenSourceGone)duration=Math.Min(duration,SourceLeaseMs);
        DisplayDurationMs=duration;lastPresentedAt=now();
        sender.SendSubtitleWithLineHeight(DisplayText,duration,box,CaptionSizing.LineHeight(source,box),replaces:replaces);
    }

    /// <summary>Paketteki Türkçe hemen gösterilir; süren çevirinin sonucu (eski satır) artık gösterilmez.</summary>
    private Action? ShowPacked(Request request, PackMatch packed,LineOrigin origin=LineOrigin.Pack)
    {
        foreach (var old in waiting){Write(old, $"atıldı: sonraki satır paketten geldi (#{request.Number})");LineDiscarded?.Invoke(old.Source,"superseded_by_reviewed_line");}
        waiting.Clear();
        if(origin==LineOrigin.Pack)PackHits++;
        var source = request.Source;
        var translated = KeepVisibleTurns(source,packed.Text);
        var shouldSend = stabilizer.ShouldSend(source, translated);
        Remember(request.Number, source, shouldSend ? translated : null);
        var pack = PackName?.Invoke() is { } name ? "paket:" + name : "paket";
        if (!shouldSend)
        {
            Write(request, $"{SubtitleLog.Excerpt(source)} → {pack}, zaten hedef dilde, gösterilmedi");
            return null;
        }
        Write(request, $"{SubtitleLog.Excerpt(source)} → {pack}");
        lastShown = request.Number;
        Present(source,translated,request.Box,15000);
        LastPair = (source, translated);
        LastBox = request.Box;
        LastOrigin = origin==LineOrigin.Cache?"cache":"paket";
        var read = request.Read;
        var metrics = AddAcquisitionMetrics(LineMetrics.Measure(read.CapturedAt, read.OcrMs, null, now(), read.Confidence, origin),request,request.QueuedAt);
        LastMetrics = metrics;
        var measured = MetricsReady;
        var shown = PairShown;
        var speech = SpeechReady;
        return () =>
        {
            measured?.Invoke(metrics);
            shown?.Invoke(source, translated);
            speech?.Invoke(packed.Spoken);
        };
    }

    /// <summary>Az önce kalkıp geri gelen satır: çevirmene gitmeden eski çevirisi yeniden gösterilir.</summary>
    private Action? Restore(string source, TextBox? box)
    {
        // Restore bypasses Enqueue. An old OCR spelling must not replay a
        // second translation of the exact turn that is already visible.
        if(GuardDamagedRereads&&DialogueBlockOnly&&DisplayText.Length>0&&LastPair is {} visible
            &&now()-Math.Max(lastPresentedAt,lastRenewedAt)<=1500&&DialogueIdentity.SameUtterance(source,visible.Source)){
            lineOnScreen=lastShown;lastSent=(source,ReadingScore(source),now());TraceContinuity(source,"kept_identical_visible_dialogue");return null;
        }
        // Geri gelen satır hâlâ ekrandaki satırdır; yarım yeniden okumaları yeni satır sayılmasın.
        if (lastSent is { } last && (Related(source, last.Source) || AllLinesCovered(source, last.Source)))
        {
            // Geri gelen okuma daha iyiyse ("Go to Pacific Bluffs."), artık ekrandaki satır odur.
            var restoredScore = ReadingScore(source);
            lastSent = restoredScore > last.Score ? (source, restoredScore, now()) : last with { At = now() };
            // Geri gelen okuma son çevrilen tam satırın yarım hâliyse ("Get Franklin close to the"), yarım okumanın
            // eski çevirisi değil tam satırın çevirisi gösterilir.
            if (HoldWithoutPacks || PackLookup is not null)
            {
                var full = pairs.FindLastIndex(pair => pair.Source == last.Source);
                if (full >= 0 && last.Source != source && AllLinesCovered(source, last.Source) && ReadingScore(source) < last.Score)
                {
                    var (number, _, translation) = pairs[full];
                    lineOnScreen = number;
                    Write($"#{number} geri geldi (yarım okuması): {SubtitleLog.Excerpt(source)}");
                    if (translation is not null)
                    {
                        Present(last.Source,translation,box,15000);
                        LastPair = (last.Source, translation);
                        LastBox = box;
                        return ()=>PairRestored?.Invoke(last.Source,translation);
                    }
                    return null;
                }
            }
        }
        var index = pairs.FindLastIndex(pair => pair.Source == source);
        if (index >= 0)
        {
            var (number, _, translation) = pairs[index];
            lineOnScreen = number;
            Write($"#{number} geri geldi: {SubtitleLog.Excerpt(source)}");
            if (translation is null) return null;
            Present(source,translation,box,15000);
            LastPair = (source, translation);
            LastBox = box;
            return ()=>PairRestored?.Invoke(source,translation);
        }
        // Çevirisi henüz gelmediyse istek sürüyordur; satır yeniden ekranda sayılır.
        foreach (var request in Requests)
        {
            if (request.Source != source || request.Session != session || request.Superseded) continue;
            request.LeftAt = null;
            lineOnScreen = request.Number;
            return null;
        }
        // Çevirisi hiç yoksa (atlanmış ya da başarısız olmuş) normal yoldan çevrilir; bekleme ve yeniden okuma denetimi
        // de uygulanır (bozuk okuma "Yeäh? Damn." bu yoldan doğrudan çeviriye gidiyordu).
        return TranslateOrHold(source, box);
    }

    /// <summary>Süren çeviriyi, bitince de sıradakini çevirir; sıra boşalınca durur.</summary>
    private async Task Pump(Request first,CancellationTokenSource cancel)
    {
        var request = first;
        while (true)
        {
            // Olay işleyicilerinden biri hata verse de sıra takılı kalmasın.
            try { await Translate(request, cancel.Token); }
            catch { }
            lock (gate)
            {
                inFlightCancel = null;
                cancel.Dispose();
                // Ekrandan çoktan kalkmış satır çevrilmez; çevirisi zaten gösterilmeyecekti.
                var time = now();
                foreach (var old in waiting)
                {
                    if (old.Session != session) Write(old, "atıldı: oturum bitti");
                    else if (old.LeftAt is { } gone && time - gone > LateResultMs)
                        Write(old, $"atıldı: çevrilmeden ekrandan kalktı ({time - gone} ms önce)");
                }
                waiting.RemoveAll(w => w.Session != session || w.LeftAt is { } left && time - left > LateResultMs);
                var next = waiting.Count > 0 ? waiting[0] : null;
                if (next is not null) waiting.RemoveAt(0);
                inFlight = next;
                if (next is null) return;
                request = next;
                cancel = new CancellationTokenSource();
                inFlightCancel=cancel;
            }
        }
    }

    /// <summary>Süren bütün çevirilerin bitmesini bekler.</summary>
    public async Task WaitForTranslationsAsync()
    {
        while (true)
        {
            Task running;
            lock (gate) running = pump;
            if (running.IsCompleted) return;
            await running;
        }
    }

    /// <summary>Satır ekrandan kalktıktan sonra gelen çevirinin TV'de kalacağı süre (TV uygulamasıyla aynı kural).</summary>
    public static int ReadingTime(string text) => Math.Min(8000, 2000 + (text.Length * 60));

    private async Task Translate(Request request, CancellationToken token)
    {
        var source = request.Source;
        var started = now();
        // Önbellekten mi geldi, hangi motor çevirdi: yalnız günlük için (bu yöntemin beklediği çağrılar görür).
        var probe = new TranslationProbe();
        TranslationProbe.Current = probe;
        string translated;
        try
        {
            translated = await translator.TranslateAsync(source, token);
        }
        catch (Exception error)
        {
            lock (gate)
            {
                // Yerine uzamış okuması gelen satırın bırakılan çevirisi hata sayılmaz.
                if (request.Session != session || request.Superseded) return;
                var retry = request.Number == lineOnScreen ? ", satır ekrandayken yeniden denenecek" : "";
                Write(request, $"hata ({now() - started} ms): {(error as TranslatorException)?.Status.ToString() ?? error.GetType().Name}{retry}");
                // Model eksikse ya da geçici bir hata olduysa satır ekranda kaldıkça (saniyede en çok bir kez) yeniden denenir.
                LastError = (error as TranslatorException)?.Status??(error is HttpRequestException or TaskCanceledException?TranslatorStatus.ServiceUnreachable:TranslatorStatus.EngineFailed);
                if(LastError==TranslatorStatus.OutputRejected){
                    failedOutputCount=failedOutputSource==source?Math.Min(4,failedOutputCount+1):1;
                    failedOutputSource=source;
                }
                if (request.Number == lineOnScreen) stabilizer.ForgetSent(LastError==TranslatorStatus.OutputRejected?Math.Min(8000,1000*(1<<Math.Max(0,failedOutputCount-1))):null);
            }
            var detail=(error as TranslatorException)?.DetailCode;
            LineDiscarded?.Invoke(source,"translation_failed_"+(LastError?.ToString()??error.GetType().Name)+(detail is null?"":";detail="+detail));
            TranslationResult?.Invoke(LastError);
            return;
        }

        var finished = now();
        var result = $"{probe.Outcome()} {now() - started} ms";
        lock (gate)
        {
            if (request.Session != session)
            {
                Write(request, $"{result}, atıldı: oturum bitti");
                return;
            }
            if(request.Superseded)return;
            LastError = null;failedOutputSource="";failedOutputCount=0;
        }
        TranslationResult?.Invoke(null);

        LineMetrics metrics;
        lock (gate)
        {
            if (request.Session != session) return;
            // A cancelled provider may still finish. Never repopulate the replay cache
            // with text that belongs to another card or was superseded.
            if(request.Superseded){LineDiscarded?.Invoke(source,"superseded_reading");return;}
            translated=KeepVisibleTurns(source,translated);
            var shouldSend = stabilizer.ShouldSend(source, translated);
            Remember(request.Number, source, shouldSend ? translated : null);
            if (request.Number <= lastShown || !shouldSend)
            {
                var reason = !shouldSend ? "zaten hedef dilde"
                    : $"daha yeni satır gösterildi (#{lastShown})";
                Write(request, $"{result}, atıldı: {reason}");
                LineDiscarded?.Invoke(source,"newer_line_already_shown");
                return;
            }
            var onScreen = request.Number == lineOnScreen;
            if(DropOffscreenResults&&!onScreen){LineDiscarded?.Invoke(source,"offscreen_latest_mode");return;}
            // Satır ekrandan çoktan kalktıysa çevirisi sonraki sahnenin üstüne düşmesin.
            if (!onScreen && request.LeftAt is { } left && now() - left > LateResultMs)
            {
                Write(request, $"{result}, geç: satır {now() - left} ms önce kalktı, gösterilmedi");
                LineDiscarded?.Invoke(source,"late_result");
                return;
            }
            Write(request, $"{result}, gösterildi{(onScreen ? "" : " (satır kalkmıştı)")}");
            lastShown = request.Number;
            // Satır hâlâ ekrandaysa kalkınca silinir; kalktıysa okunacak kadar gösterilir.
            Present(source,translated,request.Box,onScreen?15000:Math.Min(ReadingTime(translated),ExpireWhenSourceGone?Math.Max(700,MinimumDisplayMs):8000));
            LastPair = (source, translated);
            LastBox = request.Box;
            LastOrigin = "motor";
            var read = request.Read;
            metrics = AddAcquisitionMetrics(LineMetrics.Measure(read.CapturedAt, read.OcrMs, (started, finished), now(), read.Confidence, LineOrigin.Engine) with{QueueWaitMs=probe.QueueWaitMs,ProviderMs=probe.ProviderMs},request,started);
            LastMetrics = metrics;
        }
        MetricsReady?.Invoke(metrics);
        PairShown?.Invoke(source, translated);
        if (SpeechReady is { } speech) speech(translator.SpokenLines(source));
    }

    private void Remember(int number, string source, string? translation)
    {
        pairs.RemoveAll(pair => pair.Source == source);
        pairs.Add((number, source, translation));
        if (pairs.Count > RememberedPairs) pairs.RemoveAt(0);
    }

    private LineMetrics AddAcquisitionMetrics(LineMetrics metrics,Request request,long started)
    {
        static int Ms(long value)=>(int)Math.Clamp(value,0,int.MaxValue);
        var read=request.Read;var first=read.FirstObservedAt??read.CapturedAt;
        return metrics with{FirstObservedTotalMs=Ms(now()-first),BeforeRequestMs=Ms(request.QueuedAt-first),PipelineWaitMs=Ms(started-request.QueuedAt),QualityHoldMs=request.QualityHoldStartedAt is { } heldAt?Ms(request.QueuedAt-heldAt):null,CaptureMs=read.CaptureMs,CaptureBackend=read.CaptureBackend};
    }

    /// <summary>Okuma durunca TV'deki son altyazıyı kaldırır.</summary>
    public void Reset()
    {
        lock (gate)
        {
            Write($"hat sıfırlandı (paketten {PackHits} satır)");
            sessionStart = now();
            sawFrame = false;
            sawText = false;
            lastNote = null;
            session++;
            failedOutputSource="";failedOutputCount=0;
            lineOnScreen = null;
            waiting.Clear();
            held = null;
            lastSent = null;
            inFlightCancel?.Cancel();
            pairs.Clear();
            lastReading = Reading.Empty;
            lastReadMs = null;
            currentRead = null;
            firstObservedSource="";firstObservedAt=lastObservedAt=0;
            schedule.Reset();lastDialogueRecoveryAt=long.MinValue/2;rereadGuard.Reset();speakerContinuity.Reset();observed=Reading.Empty;
            if (stabilizer.Reset() == StabilizerAction.Clear||DisplayText.Length>0) ClearCaption();
        }
    }
}

