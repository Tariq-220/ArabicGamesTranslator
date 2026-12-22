// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Auxiliary areas never share a candidate/queue/display with dialogue.
/// One area per submitted frame; one in-flight translation and one latest candidate per area.
/// No provider or subscriber is called while holding a state lock.</summary>
public sealed class ReadingAreaSession : IDisposable
{
    private sealed class State(ReadingArea area, ITextReader reader)
    {
        public readonly ReadingArea Area=area;
        public readonly ITextReader Reader=reader;
        public readonly PhonePanelTracker Phone=new();public int FullWidth,FullHeight;public TextBox? PhoneBounds; public TextBox SourceBounds,DisplayedSourceBounds;public PanelLayout? OwnedMessages;public long PhoneVerifiedAt=long.MinValue/2;
        public string Candidate="", Sent="", LastResult="",TranslationError="";
        public string? ConfirmedMapTitle;
        public Reading SourceReading=Reading.Empty;
        public long Since, Seen, ReadAt=long.MinValue/2, Revision, Generation;
        public Frame? CachedFrame;public Reading CachedReading=Reading.Empty;public long CachedAt;
        public long MapFallbackAt=long.MinValue/2;
        public bool PrioritizeMapRead;
        public Frame? ProvenMapCrop;
        public Reading? ProvenMapReading;
        public (CropRegion Search,CropRegion Card,Frame Frame,Reading Reading)? RecoveredMap;
        public long PhoneFallbackAt=long.MinValue/2,FullPhoneUntil=long.MinValue/2,NotificationFallbackAt=long.MinValue/2,NoticeRecoveryAt=long.MinValue/2,PhoneRecoveryAt=long.MinValue/2;
        public CancellationTokenSource? ActiveTranslation;
        public long MapEvidenceAt=long.MinValue/2,MapProofAt=long.MinValue/2;public int Misses;public long MissingSince;public bool Busy, Visible,ConfirmNotification,ConfirmPhone,StrongPhone;public long RetryAt;public int Failures;
        public CropRegion? Output;public PanelLayout? Panel,LastPanel,LastSourcePanel;public Frame? PanelFrame;public long LastEmit;public string LastRejected="";
        public readonly Dictionary<string,string> Cache=new(StringComparer.Ordinal);
        public readonly HashSet<string> RejectedPieces=new(StringComparer.Ordinal);
    }
    private readonly object gate=new();
    private readonly List<State> states;
    private readonly ITextTranslator translator;
    private readonly Func<ITextReader> makeReader;
    private readonly Func<ReadingArea,ITextReader>? selectReader;
    private readonly Func<long> now;
    private readonly Func<string,string?>? reviewed,saved;
    private readonly Func<string,TextBox,bool>? dialogue;
    private readonly bool requireMapScene;
    private readonly Func<Frame,Reading,PanelLayout,PanelLayout> notificationLayout;
    private const double SceneHeaderHeight=.55;
    private ITextReader? sceneReader;private Frame? sceneHeader;private TextBox? navigation;private bool onMap,navigationFromControls,controlsChecked;private ulong? sceneProof,controlFrameProof;private long sceneAt=long.MinValue/2;
    private ulong? phoneControlProof;
    private long phoneMapProbeAt=long.MinValue/2;
    private static readonly TextBox MapControlBounds=new(.70,.48,1,1);
    private readonly CancellationTokenSource lifetime=new();
    private int cursor, processing;private static long captionRevision=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()*1000;private State? phoneOwner;private bool mapSceneVerified;
    private bool disposed;
    private ReadingTiming timing=new();
    /// <summary>Windows pixel-deterministic OCR: reuse only byte-identical crops, refresh every second.</summary>
    public bool ReuseIdenticalFrames {get;set;}
    public void SetTiming(ReadingTiming value){lock(gate)timing=value.Validate();}
    public event Action<AreaCaption>? Caption;
    public event Action<string,string>? Failed;
    public event Action<string,string>? Status;
    public event Action<AreaTrace>? Trace;
    private static string Key(string text)=>TextMatch.Normalize(text)+(text.Contains('?')?"?":"");
    private static string[] Pieces(State state,string source,PanelLayout? panel)=>panel is {Cells.Count:>0}?panel.Cells.Select(c=>c.Source).DistinctBy(Key).ToArray():state.Area.Kind==ReadingAreaKind.MapCard?MapTextPieces.Split(source):[source];
    private string RejectedOutput(string source)=>(translator as IRejectedTranslationDiagnostics)?.RejectedOutput(source)??"";

    public ReadingAreaSession(IEnumerable<ReadingArea> areas, Func<ITextReader> makeReader,
        ITextTranslator translator, Func<long>? clock=null,Func<string,string?>? reviewedLookup=null,Func<string,TextBox,bool>? isDialogue=null,string? game=null,Func<Frame,Reading,PanelLayout,PanelLayout>? arrangeNotification=null,Func<ReadingArea,ITextReader>? selectReader=null,Func<string,string?>? savedLookup=null)
    {
        notificationLayout=arrangeNotification??SourceCardLayout.Notification;
        this.translator=translator;this.makeReader=makeReader;this.selectReader=selectReader;reviewed=reviewedLookup;saved=savedLookup;dialogue=isDialogue;now=clock??(()=>Environment.TickCount64);requireMapScene=MapSceneEvidence.Required(game);
        states=ReadingArea.Unique(areas).Where(a=>a.Enabled&&a.Kind!=ReadingAreaKind.Dialogue).Take(24)
            .GroupBy(a=>a.Id,StringComparer.Ordinal).Select(g=>new State(g.First().Validate(),ReaderFor(g.First()))).ToList();
    }

    private ITextReader ReaderFor(ReadingArea area)=>selectReader?.Invoke(area)??makeReader();

    public void UpdateAreas(IEnumerable<ReadingArea> areas)
    {
        var next=ReadingArea.Unique(areas).Where(a=>a.Enabled&&a.Kind!=ReadingAreaKind.Dialogue).Take(24).GroupBy(a=>a.Id,StringComparer.Ordinal).Select(g=>g.First().Validate()).ToArray();
        var removed=new List<State>();
        lock(gate){if(disposed)return;var updated=new List<State>();foreach(var area in next){var previous=states.FirstOrDefault(s=>s.Area.Id==area.Id);if(previous is not null&&previous.Area==area)updated.Add(previous);else{var state=new State(area,previous is not null&&previous.Area.OcrReader==area.OcrReader?previous.Reader:ReaderFor(area)){Revision=previous is null?0:previous.Revision+1};if(previous is not null)foreach(var pair in previous.Cache)state.Cache[pair.Key]=pair.Value;updated.Add(state);}}removed=states.Except(updated).ToList();states.Clear();states.AddRange(updated);cursor=0;}
        foreach(var old in removed)ClearConflicting(old);
    }

    public Task ProcessAsync(Frame frame)
    {
        if(Interlocked.Exchange(ref processing,1)!=0)return Task.CompletedTask;
        return Task.Run(()=>ProcessFrame(frame));
    }
    private void ProcessFrame(Frame frame)
    {
        try
        {
            mapProbeFrame=null;
            State? state=null;bool earlyPhoneRead=false;
            lock(gate)
            {
                if(disposed||states.Count==0)return;
                for(var n=0;n<states.Count;n++)
                {
                    var possible=states[cursor++%states.Count];
                    var interval=timing.AreaReadMs??possible.Area.IntervalMs;
                    // Alternate phone positions stay available, but a losing card need not OCR
                    // the same open handset at dialogue cadence after a winner is visible.
                    if(possible.Area.Kind==ReadingAreaKind.Phone&&states.Any(other=>other!=possible&&other.Area.Kind==ReadingAreaKind.Phone&&other.Visible&&other.Misses==0&&other.OwnedMessages is not null&&now()-other.PhoneVerifiedAt<900))interval=Math.Max(interval,750);
                    // One early confirmation of a new notification. Settle=120 must not wait
                    // an entire 450 ms background reading interval before the provider can start.
                    if(possible.Area.Kind==ReadingAreaKind.Notification&&possible.ConfirmNotification&&!possible.Busy&&now()>=possible.RetryAt)interval=Math.Min(interval,Math.Max(50,timing.SettleMs));
                    int normalInterval=interval;
                    if(possible.ConfirmPhone&&!possible.Busy&&now()>=possible.RetryAt)
                        interval=Math.Min(interval,Math.Max(65,timing.SettleMs));
                    if(possible.Visible&&possible.Misses>0&&possible.Area.Kind is ReadingAreaKind.Menu or ReadingAreaKind.MapCard)
                        interval=Math.Min(interval,125);
                    if(possible.PrioritizeMapRead&&!possible.Busy)interval=Math.Min(interval,80);
                    if(possible.Area.Kind==ReadingAreaKind.MapCard&&possible.Visible&&onMap&&possible.MapProofAt>0&&
                        navigation is {} nav&&sceneProof is {} proof&&NavigationProof(frame,nav)!=proof)
                        interval=Math.Min(interval,150);
                    if(now()-possible.ReadAt<interval)continue;
                    earlyPhoneRead=possible.ConfirmPhone&&now()-possible.ReadAt<normalInterval;
                    possible.ReadAt=now();possible.ConfirmNotification=possible.ConfirmPhone=false;state=possible;break;
                }
            }
            if(state is null)return;
            var s=state;bool mapSceneLost=false;s.FullWidth=frame.Width;s.FullHeight=frame.Height;
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.Phone&&onMap&&MapVisible(frame,true)){
                ClearPhoneOwners();Status?.Invoke(s.Area.Id,"صفحة الخريطة مفتوحة؛ أُوقفت قراءة الجوال حتى العودة للعب.");return;
            }
            if(s.Area.Kind==ReadingAreaKind.Phone&&!s.Area.Independent&&s.Area.AutoDetect&&OutsideVerifiedPhone(s)){
                ClearConflicting(s);Status?.Invoke(s.Area.Id,"الجوال ظاهر خارج هذه البطاقة؛ بقيت قراءته لبطاقته الحالية.");return;
            }
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&mapSceneVerified&&(s.Visible||s.Candidate.Length>0)){
                var visible=MapVisible(frame,true);
                mapSceneLost=mapSceneVerified&&!visible;
                if(visible)ClearPhoneOwners();
            }
            var source=s.Area.Source;var actualSource=new TextBox(source.Left,source.Top,source.Right,source.Bottom);
            var crop=frame.Crop((int)(source.Left*frame.Width),(int)(source.Top*frame.Height),
                Math.Max(1,(int)((source.Right-source.Left)*frame.Width)),Math.Max(1,(int)((source.Bottom-source.Top)*frame.Height)));
            var boundedNotice=source.Bottom-source.Top<=.45&&(source.Right-source.Left)*(source.Bottom-source.Top)<=.20;
            Frame? fullPhone=null,fullNotice=null;var selectedSource=actualSource;bool locatedPhone=false,locatedNotification=false,verifyNotification=false;
            if(s.Area.Kind==ReadingAreaKind.Phone&&s.Area.Structured&&s.Area.AutoDetect){
                fullPhone=crop;locatedPhone=now()<s.FullPhoneUntil;
                if(now()>=s.FullPhoneUntil){var detected=SpatialText.FindPhone(crop);var phone=s.Phone.Locate(detected,now());
                    if(phone is not null&&(detected is not null||SpatialText.PhoneSurfacePresent(crop,phone))){locatedPhone=true;actualSource=new TextBox(phone.Left,phone.Top,phone.Right,phone.Bottom).PlacedIn(actualSource);crop=RegionCropper.Crop(crop,phone);}
                    else if((!SpatialText.PhoneSurfacePresent(crop,new(0,1,0,1))&&!(s.Visible&&s.Misses<2&&now()-s.Seen<1200))||now()-s.PhoneFallbackAt<(s.Visible?250:1000)){
                        if(requireMapScene&&(s.Visible||s.Candidate.Length>0)&&MapVisible(frame,false)){ClearPhoneOwners();return;}
                        Observe(s,"",null,crop);return;
                    }else s.PhoneFallbackAt=now();
                }
            }
            if(s.Area.Kind==ReadingAreaKind.Notification&&s.Area.Structured&&s.Area.AutoDetect){
                if(boundedNotice)fullNotice=crop;
                var message=SpatialText.FindMessage(crop);
                if(message is null){message=SpatialText.FindCompactMessage(crop);verifyNotification=message is not null;}
                if(message is null&&boundedNotice){message=SpatialText.FindExtendedMessage(crop);verifyNotification=message is not null;}
                if(message is null){
                    // A user-selected card can fill its ROI or be clipped. Geometry
                    // failure is not proof that its sender and message are absent.
                    if(!boundedNotice||!SpatialText.PhoneSurfacePresent(crop,new(0,1,0,1))&&!NotificationReadingEvidence.MayContainDarkNotice(crop)){Status?.Invoke(s.Area.Id,"لم تُكتشف بطاقة التنبيه داخل المنطقة.");Observe(s,"",null,crop);return;}
                    if(now()-s.NotificationFallbackAt<100)return;
                    s.NotificationFallbackAt=now();verifyNotification=true;
                }else{
                    // Detection samples a six-pixel grid. Keep one grid cell of
                    // padding so rounded edges and the speech tail are not cut.
                    message=new CropRegion(Math.Max(0,message.Top-6.0/crop.Height),Math.Min(1,message.Bottom+6.0/crop.Height),Math.Max(0,message.Left-6.0/crop.Width),Math.Min(1,message.Right+6.0/crop.Width));
                    locatedNotification=true;actualSource=new TextBox(message.Left,message.Top,message.Right,message.Bottom).PlacedIn(actualSource);crop=RegionCropper.Crop(crop,message);
                }
            }
            lifetime.Token.ThrowIfCancellationRequested();
            var unchanged=ReuseIdenticalFrames&&(s.Area.Kind!=ReadingAreaKind.MapCard||s.CachedReading.Lines.Count>0)&&s.CachedFrame is {} previous&&now()-s.CachedAt<1000&&previous.Width==crop.Width&&previous.Height==crop.Height&&previous.Stride==crop.Stride&&previous.Pixels.AsSpan().SequenceEqual(crop.Pixels);
            var reading=unchanged?s.CachedReading:s.Area.Kind==ReadingAreaKind.Instructions?s.Reader.ReadLines(crop,true):s.Area.Kind==ReadingAreaKind.MapCard?(s.Area.UsesMapOverlay?MapFieldText.Split(s.Reader.ReadSpatial(crop)):s.Reader.ReadMap(crop)):s.Area.Kind==ReadingAreaKind.Controls?s.Reader.ReadInterface(Math.Max(crop.Width,crop.Height)<=540?crop.Scaled(2):crop,s.Area.Kind):s.Area.Kind==ReadingAreaKind.Menu?s.Reader.ReadInterface(crop,s.Area.Kind):s.Reader.ReadSpatial(crop);
            // An automatically detected inner light rectangle can omit the contact/header.
            // Recover only inside the original user box, at most one extra read per second.
            bool innerHeader=reading.Lines.Any(l=>l.Box is {} b&&b.Top<.22&&(ArabicGameNames.Speaker(l.Text.Trim()) is not null&&(b.Left+b.Right)/2 is >=.25 and <=.75||System.Text.RegularExpressions.Regex.IsMatch(l.Text.Trim(),@"^[0-9]{1,3} Members?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)));
            if(fullPhone is not null&&crop!=fullPhone&&!PhoneReadingEvidence.Incompatible(reading,true)&&(!innerHeader||!PhoneReadingEvidence.Accepts(crop,reading,new(actualSource.Top,actualSource.Bottom,actualSource.Left,actualSource.Right),locatedPhone,false))&&now()-s.PhoneFallbackAt>=1500){
                s.PhoneFallbackAt=now();var complete=s.Reader.ReadSpatial(fullPhone);
                if(requireMapScene&&MapSceneEvidence.CardPresent(fullPhone,complete)){ClearConflicting(s);Status?.Invoke(s.Area.Id,"المنطقة الكاملة وصف خريطة؛ مُنعت فقاعات الجوال.");return;}
                bool fullEvidence=PhoneReadingEvidence.VerifiedConversation(fullPhone,complete,source)||PhoneReadingEvidence.Accepts(fullPhone,complete,source,false,false)&&fullPhone.Height>=fullPhone.Width*.95;
                if(fullEvidence){reading=complete;crop=fullPhone;actualSource=selectedSource;s.FullPhoneUntil=now()+1500;}
            }
            if(fullPhone is not null&&crop==fullPhone&&PhoneReadingEvidence.Accepts(crop,reading,source,false,false))s.FullPhoneUntil=now()+1500;
            // Retry a bounded handset ROI at higher resolution when OCR sees
            // several message-like rows but missed the header/bubble evidence.
            // Keep the same verification (on original pixels) and ownership checks.
            if(s.Area.Kind==ReadingAreaKind.Phone&&s.Area.Structured&&
                (source.Right-source.Left)*(source.Bottom-source.Top)<=.45&&reading.Lines.Count>=2&&
                reading.Text.Count(char.IsLetter)>=20&&!PhoneReadingEvidence.Incompatible(reading,true)&&
                !PhoneReadingEvidence.Accepts(crop,reading,new(actualSource.Top,actualSource.Bottom,actualSource.Left,actualSource.Right),locatedPhone,false)&&
                now()-s.PhoneRecoveryAt>=1000){
                var handset=fullPhone??crop;
                if(handset.Height>=handset.Width*.95&&Math.Max(handset.Width,handset.Height)<=850&&
                    (locatedPhone||SpatialText.PhoneSurfacePresent(handset,new(0,1,0,1))||reading.Lines.Any(l=>ArabicGameNames.Speaker(l.Text.Trim()) is not null))){
                    s.PhoneRecoveryAt=now();
                    var retry=s.Reader.ReadSpatial(handset.Scaled(2).Fit(1440));
                    if(PhoneReadingEvidence.VerifiedConversation(handset,retry,source)&&
                        (!requireMapScene||!MapSceneEvidence.CardPresent(handset,retry))){
                        reading=retry;crop=handset;actualSource=selectedSource;unchanged=false;
                        s.FullPhoneUntil=now()+1500;locatedPhone=true;
                        Trace?.Invoke(new(s.Area.Id,s.Area.Name,"","","phone_ocr_recovered"));
                    }
                }
            }

            // A header-only read is not evidence that the message body is absent.
            // Retry once in the selected card ROI, never the full screen, and
            // validate the recovered spatial text against the original pixels.
            if(fullNotice is not null&&!NotificationReadingEvidence.HasBody(reading)&&
                (locatedNotification||verifyNotification)&&now()-s.NoticeRecoveryAt>=400&&
                (crop!=fullNotice||Math.Max(fullNotice.Width,fullNotice.Height)<=600)){
                s.NoticeRecoveryAt=now();
                var recoveryFrame=Math.Max(fullNotice.Width,fullNotice.Height)<=600?fullNotice.Scaled(2).Fit(1000):fullNotice;
                var recovered=s.Reader.ReadSpatial(recoveryFrame);
                if(NotificationReadingEvidence.Accepts(fullNotice,recovered,(text,b)=>dialogue?.Invoke(text,b.PlacedIn(selectedSource))??false,boundedCard:true)){
                    reading=recovered;crop=fullNotice;actualSource=selectedSource;unchanged=false;
                    locatedNotification=true;verifyNotification=true;
                    Trace?.Invoke(new(s.Area.Id,s.Area.Name,"","","notification_ocr_recovered"));
                }
            }
            lock(gate){if(disposed||!states.Contains(s))return;}
            if(ReuseIdenticalFrames&&!unchanged){s.CachedReading=reading;s.CachedAt=now();s.CachedFrame=crop;}
            if(s.Area.Kind==ReadingAreaKind.Notification&&!NotificationReadingEvidence.HasBody(reading)){
                var rejected=Key(reading.Text);if(rejected.Length>0&&s.LastRejected!=rejected){s.LastRejected=rejected;Trace?.Invoke(new(s.Area.Id,s.Area.Name,reading.Text,"",verifyNotification?"ignored_unverified_notification":"ignored_notice_no_body",Error:"NoBody"));}
                Observe(s,"",null,crop);return;
            }
            if(verifyNotification&&!NotificationReadingEvidence.Accepts(crop,reading,(text,b)=>dialogue?.Invoke(text,b.PlacedIn(actualSource))??false,boundedCard:locatedNotification||boundedNotice)){
                var rejected=Key(reading.Text);if(s.LastRejected!=rejected){s.LastRejected=rejected;Trace?.Invoke(new(s.Area.Id,s.Area.Name,reading.Text,"","ignored_unverified_notification"));}
                Status?.Invoke(s.Area.Id,"اكتُشف شكل محتمل؛ بانتظار نص رسالة واضح داخل بطاقة تنبيه مؤكدة.");Observe(s,"",null,crop);return;
            }
            s.SourceBounds=new((int)(actualSource.Left*frame.Width)/(double)frame.Width,(int)(actualSource.Top*frame.Height)/(double)frame.Height,actualSource.Right,actualSource.Bottom);
            if(s.Area.Kind==ReadingAreaKind.MapCard&&requireMapScene)
            {
                if(reading.Lines.Count>0||mapSceneLost)s.RecoveredMap=null;
                else if(HeaderHasInk(frame)&&MapVisible(frame,true)){
                    if(s.RecoveredMap is {} stored){
                        var current=RegionCropper.Crop(RegionCropper.Crop(frame,stored.Search),stored.Card);
                        if(current.Width==stored.Frame.Width&&current.Height==stored.Frame.Height&&current.Stride==stored.Frame.Stride&&
                            current.Pixels.AsSpan().SequenceEqual(stored.Frame.Pixels)){
                            crop=current;reading=stored.Reading;actualSource=Bounds(stored.Card).PlacedIn(Bounds(stored.Search));unchanged=false;s.SourceBounds=actualSource;
                        }
                    }
                    if(reading.Lines.Count==0&&now()-s.MapFallbackAt>=1200){
                        s.MapFallbackAt=now();
                        var search=new CropRegion(.17,.84,.25,.91);
                        var wide=RegionCropper.Crop(frame,search);
                        var measured=s.Reader.ReadSpatial(wide.Fit(1120));
                        if(MapSceneEvidence.FindCard(wide,measured) is {} selected){
                            crop=RegionCropper.Crop(wide,selected.Bounds);
                            actualSource=Bounds(selected.Bounds).PlacedIn(Bounds(search));
                            reading=selected.Reading;unchanged=false;s.SourceBounds=actualSource;
                            s.RecoveredMap=(search,selected.Bounds,crop,reading);
                        }
                    }
                }
            }
            var allSpatialText=reading;
            if(verifyNotification)locatedNotification=true;
            if(s.Area.Kind==ReadingAreaKind.Tip){
                reading=TipReading.Select(crop,reading);
                if(requireMapScene&&(onMap&&mapSceneVerified&&MapVisible(frame,false)||CurrentMapCardStillVisible(frame))){
                    ClearConflicting(s,"التلميحات متوقفة أثناء عرض الخريطة.");return;
                }
                if(reading.Lines.Count==0&&allSpatialText.Lines.Count>0){Observe(s,"",null,crop);Status?.Invoke(s.Area.Id,"قُرئ نص داخل المنطقة؛ لم تتأكد لوحة تلميح.");return;}
            }
            if(s.Area.Kind==ReadingAreaKind.Menu&&s.Area.AutoDetect){
                var raw=reading;
                reading=MenuReading.Select(crop,raw,!states.Any(x=>x.Area.Kind==ReadingAreaKind.MapCard));
                // An empty OCR result needs its ordinary grace period, but an identified
                // gameplay dialogue in place of the menu is positive exit evidence.
                if(reading.Lines.Count==0&&(s.Visible||s.Candidate.Length>0)&&
                    raw.Lines.Any(l=>l.Box is {} box&&dialogue?.Invoke(l.Text,box.PlacedIn(actualSource))==true)){
                    ClearConflicting(s,"انتهت القائمة؛ ظهر حوار اللعب.");return;
                }
            }
            bool localMap=requireMapScene&&(s.Area.Kind is ReadingAreaKind.MapCard or ReadingAreaKind.Phone or ReadingAreaKind.Instructions)&&MapSceneEvidence.CardPresent(crop,reading);
            if(localMap&&s.Area.Kind==ReadingAreaKind.Phone){ClearConflicting(s);Status?.Invoke(s.Area.Id,"هذا وصف خريطة؛ بقي لبطاقة الخريطة.");return;}
            bool mapProof=s.Area.Kind==ReadingAreaKind.MapCard&&(localMap||requireMapScene&&HeaderHasInk(frame)&&MapVisible(frame,true));
            bool sameProvenMapCrop=mapSceneLost&&s.Visible&&s.ProvenMapCrop is {} proven&&
                now()-s.MapProofAt<380&&UiRowRecovery.SamePixels(proven,crop);
            // Map navigation OCR can miss while the exact mission card is still
            // visible over a moving map. Keep a short, non-renewable window
            // based on the last *independently proven* card, not a phone claim.
            bool sameProvenMapText=requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&!mapProof&&
                s.ProvenMapReading is {} previousMap&&now()-s.MapProofAt<1800&&
                MapSceneEvidence.SameProvenCard(crop,previousMap,reading);
            if(mapProof){
                lock(gate){
                    s.MapEvidenceAt=s.MapProofAt=now();s.SourceReading=reading;
                    if(reading.Lines.Count>0){s.ProvenMapCrop=crop;s.ProvenMapReading=reading;if(localMap&&s.Candidate.Length==0)s.PrioritizeMapRead=true;}
                }
                ClearPhoneOwners();ReleaseMapConflicts();
                if(localMap)ClearStalePauseMenu();
            }
            if(s.Area.Kind==ReadingAreaKind.MapCard&&mapSceneLost&&!localMap&&!sameProvenMapCrop&&!sameProvenMapText){ClearConflicting(s,"لم تعد دلائل الخريطة ظاهرة؛ أُزيل الوصف السابق.");return;}
            if(sameProvenMapCrop&&reading.Lines.Count==0)return;
            // Scene proof must precede the ownership filter: a stale handset
            // claim must never remove the very map text needed to reclaim it.
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&(mapSceneVerified||HeaderHasInk(frame))&&MapVisible(frame,true))ClearPhoneOwners();
            if(s.Area.Kind is not (ReadingAreaKind.Phone or ReadingAreaKind.Notification)&&!mapProof&&!sameProvenMapText){
                var originalCount=reading.Lines.Count;reading=WithoutMessageText(reading,actualSource,false,verifiedOnly:s.Area.Kind==ReadingAreaKind.MapCard,
                    requireTextMatch:s.Area.Kind is ReadingAreaKind.MapCard or ReadingAreaKind.Menu or ReadingAreaKind.Tip);
                if(originalCount>0&&reading.Lines.Count==0){ClearConflicting(s);return;}
            }
            if(s.Area.Kind==ReadingAreaKind.Instructions){
                var originalCount=reading.Lines.Count;
                TextBox[] mapBoxes;
                lock(gate)mapBoxes=states.Where(x=>x.Area.Kind==ReadingAreaKind.MapCard)
                    .Select(x=>Bounds(x.Area.Source)).Where(box=>Intersection(box,actualSource)>.15).ToArray();
                var sceneOwnsOverlappingText=mapBoxes.Length>0&&(localMap||requireMapScene&&(onMap||HeaderHasInk(frame))&&MapVisible(frame,true,allowControls:false));
                reading=new Reading(reading.Lines.Where(l=>l.Box is not {} b||
                    !(dialogue?.Invoke(l.Text,b.PlacedIn(actualSource))??false)&&
                    !(sceneOwnsOverlappingText&&mapBoxes.Any(box=>Intersection(box,b.PlacedIn(actualSource))>=.65))&&
                    !MapOwnsReading(new Reading([l]),actualSource)));
                if(originalCount>0&&reading.Lines.Count==0){ClearConflicting(s);return;}
            }
            // Paragraph/line boundaries are retained for menus; messages are not mixed into dialogue.
            if(s.Area.Kind==ReadingAreaKind.MapCard){var rawMap=reading;var dark=reading.Lines.Where(l=>l.Box is {} b&&SpatialText.HasDarkBackground(crop,b)).ToArray();var prose=dark.Where(l=>l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=4&&l.Text.Any(char.IsLower)).ToArray();if(!localMap)reading=new Reading(reading.Lines.Where(l=>dark.Contains(l)||prose.Length>0&&MapFieldText.Role(l.Text).Length>0&&l.Box is {} b&&prose.Any(p=>p.Box is {} pb&&b.Top>=pb.Top&&b.Right>=pb.Left&&b.Left<=pb.Right)));
                if(rawMap.Lines.Count>0&&reading.Lines.Count==0){var key=Key(rawMap.Text);if(s.LastRejected!=key){s.LastRejected=key;Trace?.Invoke(new(s.Area.Id,s.Area.Name,rawMap.Text,"","ignored_unverified_map"));}Observe(s,"",null,crop);Status?.Invoke(s.Area.Id,"قرأ OCR نصًا، لكن لم تتأكد خلفية وصف الخريطة داخل المربع؛ راجع منطقة القراءة.");return;}
            }
            reading=s.Area.Kind==ReadingAreaKind.Controls
                ?s.Area.UsesSpatialLabels?ControlPrompts.SpatialLabels(reading,crop.Width,crop.Height):ControlPrompts.Select(reading)
                :AuxiliaryReadingEvidence.Select(reading,s.Area.Kind);
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&reading.Lines.Count>0&&(mapSceneVerified||HeaderHasInk(frame))){
                var visible=MapVisible(frame,true);if(visible)ClearPhoneOwners();else if(mapSceneVerified&&!localMap&&!sameProvenMapCrop&&!sameProvenMapText){ClearConflicting(s);return;}
            }
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&reading.Lines.Count>0
                &&PhoneReadingEvidence.VerifiedConversation(crop,reading,source)&&!MapVisible(frame,true)){
                ClearConflicting(s);Status?.Invoke(s.Area.Id,"محادثة جوال مؤكدة؛ أُوقفت ترجمتها في بطاقة الخريطة.");return;
            }
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&reading.Lines.Any(l=>l.Box is {} b&&b.Top<.35&&!l.Text.Contains(':')&&ArabicGameNames.Speaker(l.Text.Trim()) is not null)&&!MapVisible(frame,true)){
                ClearConflicting(s);Status?.Invoke(s.Area.Id,"هذا اسم جهة اتصال في الجوال؛ مُنع عرضه كوصف خريطة.");return;
            }
            if(requireMapScene&&s.Area.Kind==ReadingAreaKind.MapCard&&reading.Lines.Count>0){lock(gate){s.MapEvidenceAt=now();s.SourceReading=reading;}ClearWeakPhoneOwners(reading,actualSource);ReleaseMapConflicts();}
            if(reading.Lines.Count>0)lock(gate)s.SourceReading=reading;
            var messageArea=s.Area.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification;
            var panel=s.Area.UsesMapOverlay
                ?unchanged&&s.Panel is {Kind:"map"} cachedOverlay?cachedOverlay:SourceCardLayout.BuildMapOverlay(crop,reading,s.Area.Appearance?.MatchSize==false?s.Area.FontSize*frame.Width/1920d:null)
                :s.Area.Structured||messageArea?SpatialText.Build(crop,reading,s.Area.Kind,includeImage:false):null;
            bool spatialGeometry=s.Area.UsesSpatialLabels&&allSpatialText.Lines.Any(l=>l.Box is not null);
            if(spatialGeometry)
                panel=SpatialLabelLayout.Build(crop,reading,allSpatialText,actualSource,frame.Width,frame.Height,s.Area.SpatialStyle=="cover",s.Area.Appearance?.MatchSize==false?s.Area.FontSize*frame.Height/1080d:null,s.Area.Kind);
            else if(s.Area.Kind==ReadingAreaKind.Controls)panel=ControlPrompts.Build(crop,reading);
            if(s.Area.Kind==ReadingAreaKind.MapCard&&(s.Area.MapStyle=="formatted"||s.Area.ManualOutput&&s.Area.MapStyle=="overlay")&&translator.SupportsStyledAreas&&reading.Lines.Any(l=>l.Box is not null))panel=unchanged&&s.Panel is {Kind:"map"} cachedPanel?cachedPanel:SourceCardLayout.BuildMap(crop,reading);
            if(s.Area.Kind==ReadingAreaKind.MapCard&&s.Area.MapStyle=="classic")panel=null;
            var knownPhonePage=s.Area.Kind==ReadingAreaKind.Phone&&panel is not null&&s.Phone.MatchesCurrentPage(panel);
            var verifiedPhone=s.Area.Kind==ReadingAreaKind.Phone&&PhoneReadingEvidence.VerifiedConversation(crop,reading,new(actualSource.Top,actualSource.Bottom,actualSource.Left,actualSource.Right),knownPhonePage);
            // A bounded detected notification may contain a quoted/sender label.
            // Physical overlap with an observed dialogue still belongs to dialogue.
            var verifiedNotice=s.Area.Kind==ReadingAreaKind.Notification&&(verifyNotification||
                locatedNotification&&reading.Lines.Any(l=>l.Box is {} b&&SpatialText.HasMessageSurface(crop,b))||
                !s.Area.AutoDetect&&boundedNotice&&NotificationReadingEvidence.Accepts(crop,reading,boundedCard:true))
                &&!reading.Lines.Any(l=>l.Box is {} b&&(dialogue?.Invoke(l.Text,b.PlacedIn(actualSource))??false));
            var verifiedAuthors=verifiedPhone||verifiedNotice;
            var originalMessage=reading;var wrongSource=messageArea&&PhoneReadingEvidence.Incompatible(reading,verifiedAuthors);
            if(s.Area.Kind==ReadingAreaKind.Phone)reading=PhoneReadingEvidence.WithoutGameplay(reading,verifiedPhone?crop:null);
            if(!reading.Lines.SequenceEqual(originalMessage.Lines))panel=SpatialText.Build(crop,reading,s.Area.Kind,includeImage:false);
            if(requireMapScene&&messageArea&&reading.Lines.Count>0){
                bool strongSource=MapOwnsReading(reading,actualSource,strongOnly:true);
                bool mapScene=localMap;
                if(s.Area.Kind==ReadingAreaKind.Phone){
                    var controlsProof=NavigationProof(frame,MapControlBounds);
                    bool changedControls=phoneControlProof is {} previousControls&&previousControls!=controlsProof&&
                        now()-phoneMapProbeAt>=600&&HeaderHasInk(frame);
                    phoneControlProof=controlsProof;
                    bool mapPending;
                    lock(gate)mapPending=states.Any(x=>x.Area.Kind==ReadingAreaKind.MapCard&&(x.Visible||x.Candidate.Length>0));
                    if(onMap||mapPending||!verifiedPhone||!knownPhonePage&&!HasRecentPhoneProof()||changedControls){
                        if(changedControls)phoneMapProbeAt=now();
                        mapScene=mapScene||MapVisible(frame,!knownPhonePage||mapPending||changedControls,
                            allowControls:!verifiedPhone||mapPending||changedControls);
                    }
                }
                if(strongSource||mapScene){
                    ClearConflicting(s,"هذا النص من وصف الخريطة؛ بقي في بطاقته.");
                    if(s.Area.Kind==ReadingAreaKind.Phone)ClearPhoneOwners();
                    return;
                }
            }
            if(s.Area.Kind==ReadingAreaKind.Phone&&IncomingNotification(s,crop,reading,actualSource,frame)){
                if(s.LastRejected!="notice:"+Key(reading.Text)){s.LastRejected="notice:"+Key(reading.Text);Trace?.Invoke(new(s.Area.Id,s.Area.Name,reading.Text,"","ignored_phone_notification"));}
                ClearConflicting(s);Status?.Invoke(s.Area.Id,"هذا تنبيه وارد؛ تُرك لبطاقة التنبيهات دون إظهاره كفقاعات جوال.");return;
            }
            var phoneAccepted=s.Area.Kind!=ReadingAreaKind.Phone||PhoneReadingEvidence.Accepts(crop,reading,new(actualSource.Top,actualSource.Bottom,actualSource.Left,actualSource.Right),locatedPhone,knownPhonePage);
            if(messageArea&&(PhoneReadingEvidence.Incompatible(reading,verifiedAuthors)||wrongSource&&!phoneAccepted||s.Area.Kind==ReadingAreaKind.Notification&&wrongSource)){
                var rejected=Key(originalMessage.Text);var log=s.LastRejected!=rejected;ClearConflicting(s);s.LastRejected=rejected;
                Status?.Invoke(s.Area.Id,"هذا حوار أو نص خريطة، وليس رسالة جوال؛ بقي متاحًا لقناته الأصلية.");
                if(log)Trace?.Invoke(new(s.Area.Id,s.Area.Name,originalMessage.Text,"","ignored_wrong_content"));return;
            }
            if(!phoneAccepted){var key=Key(originalMessage.Text);if(key.Length>0&&s.LastRejected!=key){s.LastRejected=key;Trace?.Invoke(new(s.Area.Id,s.Area.Name,originalMessage.Text,"","ignored_unverified_phone",Error:PhoneReadingEvidence.Describe(crop,originalMessage,locatedPhone)));}Status?.Invoke(s.Area.Id,"لم تتأكد محادثة الجوال؛ اختر منطقة شاشة الجوال أو بطاقة جوال السيارة.");Observe(s,"",null,crop);return;}
            if(messageArea){
                if(panel is not {Cells.Count:>0}){Status?.Invoke(s.Area.Id,"قُرئ نص بلا مواضع رسائل؛ بانتظار قراءة مكانية، دون تحويله إلى مربع حوار.");Observe(s,"",null,crop);return;}
                // A notification and a handset reader can cover the same physical
                // message. Resolve the source before stabilizing/translating it.
                if(ResolveNotificationOverlap(s,panel,actualSource))return;
                // Claim the measured cells before page stabilization or translation. Different OCR
                // spellings of this same physical message must never become another area's caption.
                lock(gate){s.PhoneBounds=actualSource;s.OwnedMessages=panel;s.PhoneVerifiedAt=now();s.StrongPhone=verifiedPhone||verifiedNotice;s.LastRejected="";}
                ReleaseConflictingOwners(s);
            }
            if(s.Area.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification&&panel is not null){panel=s.Phone.Observe(panel,now());if(panel is null){Status?.Invoke(s.Area.Id,"بانتظار نص محادثة كامل؛ لن تُعرض لوحة باسم فقط.");Observe(s,"",null,crop);return;}}
            if(messageArea&&panel is not null&&SuppressDuplicate(s,panel,actualSource))return;
            if((s.Area.UsesMapOverlay||spatialGeometry)&&panel is not {Cells.Count:>0})
            {
                Observe(s,"",null,crop);
                if(spatialGeometry&&reading.Lines.Count>0)
                    Status?.Invoke(s.Area.Id,"لا توجد مساحة كافية بجانب النص المقروء. اختر العرض بخلفية لتغطية النص.");
                else ReportReadState(s,0);
                return;
            }
            bool selectionChanged=false,firstVerifiedMap=false;
            if(mapProof&&s.Area.Kind==ReadingAreaKind.MapCard){
                // Plain/classic text mode can have no spatial panel. Its verified
                // title still belongs to the selection, not the previous request.
                var title=MapTitle(panel)??PlainMapTitle(reading);
                lock(gate){
                    selectionChanged=ConfirmedMapSelectionChange(s.LastSourcePanel??s.Panel,panel)||
                        title is not null&&s.ConfirmedMapTitle is {} previousTitle&&!TextMatch.IsSimilar(previousTitle,title,.78);
                    firstVerifiedMap=title is not null&&s.Candidate.Length==0;
                    if(!selectionChanged&&title is not null)s.ConfirmedMapTitle=title;
                }
                if(selectionChanged){
                    ClearConflicting(s,"تغيّر اختيار الخريطة؛ أُزيل الوصف السابق.");
                    lock(gate){s.MapEvidenceAt=s.MapProofAt=now();s.SourceReading=reading;s.ProvenMapCrop=crop;s.ProvenMapReading=reading;s.PrioritizeMapRead=true;s.ConfirmedMapTitle=title;}
                }
            }
            Observe(s,panel is {Cells.Count:>0}?string.Join("\n",panel.Cells.Select(c=>c.Source)):reading.Text.Trim(),!s.Area.Structured&&panel?.Kind!="map"&&s.Area.Kind!=ReadingAreaKind.Controls||panel is {Cells.Count:0}?null:panel,crop,selectionChanged||firstVerifiedMap,
                verifiedNotice&&s.Area.AutoDetect&&locatedNotification,
                s.Area.Kind==ReadingAreaKind.Menu&&s.Area.AutoDetect&&MenuReading.IsCheats(reading));
            if(!earlyPhoneRead&&verifiedPhone&&s.Area.Kind==ReadingAreaKind.Phone){
                lock(gate)s.ConfirmPhone=s.Phone.AwaitingPageConfirmation||
                    s.Candidate.Length>0&&s.Candidate!=s.Sent&&!s.Busy&&s.Failures==0&&now()-s.Since<timing.SettleMs;
            }
            ReportReadState(s,reading.Lines.Count);
        }
        catch(OperationCanceledException) { }
        catch(Exception error){if(!lifetime.IsCancellationRequested)Failed?.Invoke("ocr",error.GetType().Name);}
        finally { Volatile.Write(ref processing,0); }
    }

    private void ReportReadState(State s,int lines)
    {
        string status;lock(gate){
            var count=s.LastPanel?.Cells.Count(c=>!string.IsNullOrWhiteSpace(c.Text))??(s.Area.Kind==ReadingAreaKind.MapCard?Pieces(s,s.Candidate,null).Count(p=>s.Cache.TryGetValue(Key(p),out var value)&&value.Length>0):s.LastResult.Length>0?1:0);
            status=s.Busy?$"قُرئت {lines} أسطر · الترجمة قيد المعالجة"
                :s.Candidate.Length==0?"اللوحة موجودة، لكن OCR لم يقرأ نصًا."
                :s.TranslationError.Length>0?"تعذر طلب الترجمة: "+s.TranslationError
                :s.Failures>0?count>0?$"تُعرض {count} أجزاء · بعض الأجزاء لم تُقبل؛ المحاولة التالية تلقائية.":"قُرئ النص، لكن ناتج ترجمته لم يُقبل؛ المحاولة التالية تلقائية."
                :s.Visible&&count>0?$"تُعرض الترجمة · {count} أجزاء"
                :lines>0?$"قُرئت {lines} أسطر · بانتظار ثبات النص":"اللوحة موجودة، لكن OCR لم يقرأ نصًا.";
        }
        Status?.Invoke(s.Area.Id,status);
    }

    private Frame? mapProbeFrame;
    private bool mapProbeControls,mapProbeForced,mapProbeResult;
    private bool MapVisible(Frame frame,bool force,bool allowControls=true)
    {
        if(ReferenceEquals(mapProbeFrame,frame)&&(!allowControls||mapProbeControls)&&(!force||mapProbeForced))
            return mapProbeResult;
        mapProbeFrame=frame;mapProbeControls=allowControls;mapProbeForced=force;
        return mapProbeResult=ProbeMap(frame,force,allowControls);
    }

    private bool ProbeMap(Frame frame,bool force,bool allowControls)
    {
        // Inspect only the navigation strip, only after an area has plausible
        // content. Identical headers and stable phone pages reuse their proof.
        var at=now();if(!force&&!onMap&&at-sceneAt<500)return false;
        if(onMap&&navigation is {} nav&&sceneProof is {} proof&&at-sceneAt<1500&&NavigationProof(frame,nav)==proof)return true;
        var header=frame.Crop(0,0,frame.Width,Math.Max(1,(int)(frame.Height*SceneHeaderHeight))).Fit(1200);
        var headerNav=navigation is {} n&&!navigationFromControls?n with{Top=n.Top/SceneHeaderHeight,Bottom=n.Bottom/SceneHeaderHeight}:(TextBox?)null;
        bool cached=!navigationFromControls&&sceneHeader is {} previous&&previous.Width==header.Width&&previous.Height==header.Height&&at-sceneAt<1500&&SameNavigation(previous,header,onMap?headerNav:null);
        if(cached&&(onMap||!force||!allowControls||controlsChecked&&controlFrameProof==NavigationProof(frame,MapControlBounds)))return onMap;
        if(!force&&!onMap&&at-sceneAt<500)return false;
        try{
            if(!cached){
                sceneHeader=header;sceneAt=at;controlsChecked=false;
                var reading=(sceneReader??=makeReader()).ReadSpatial(header);onMap=MapSceneEvidence.Present(reading);
                navigation=onMap?MapSceneEvidence.Anchors(reading).Where(l=>l.Box is not null).Select(l=>l.Box!.Value.PlacedIn(new(0,0,1,SceneHeaderHeight))).Cast<TextBox?>().Aggregate((TextBox?)null,(a,b)=>a is {} old?old.Union(b!.Value):b):null;
                navigationFromControls=false;
            }
            // Top tabs/sidebar OCR can be absent while the map's distinctive
            // right-hand controls are readable. Use a small second crop only
            // for a plausible candidate, and cache its pixels as well.
            if(!onMap&&force&&allowControls){
                var controls=RegionCropper.Crop(frame,new(MapControlBounds.Top,MapControlBounds.Bottom,MapControlBounds.Left,MapControlBounds.Right)).Fit(600);
                controlFrameProof=NavigationProof(frame,MapControlBounds);controlsChecked=true;
                var reading=(sceneReader??=makeReader()).ReadSpatial(controls);onMap=MapSceneEvidence.ControlsPresent(reading);
                if(onMap){navigation=MapSceneEvidence.ControlAnchors(reading).Where(l=>l.Box is not null).Select(l=>l.Box!.Value.PlacedIn(MapControlBounds)).Cast<TextBox?>().Aggregate((TextBox?)null,(a,b)=>a is {} old?old.Union(b!.Value):b);navigationFromControls=true;}
            }
            if(onMap)mapSceneVerified=true;
            sceneProof=onMap&&navigation is {} bounds?NavigationProof(frame,bounds):null;return onMap;
        }
        catch{onMap=false;sceneAt=long.MinValue/2;return false;}
    }
    private static ulong NavigationProof(Frame frame,TextBox nav){ulong hash=14695981039346656037;int left=Math.Clamp((int)(nav.Left*frame.Width)-3,0,frame.Width-1),right=Math.Clamp((int)(nav.Right*frame.Width)+3,left+1,frame.Width),top=Math.Clamp((int)(nav.Top*frame.Height)-3,0,frame.Height-1),bottom=Math.Clamp((int)(nav.Bottom*frame.Height)+3,top+1,frame.Height);for(int y=top;y<bottom;y+=3)for(int x=left;x<right;x+=3){int n=y*frame.Stride+x*4;hash=(hash^(uint)((frame.Pixels[n]/8)|frame.Pixels[n+1]/8<<5|frame.Pixels[n+2]/8<<10))*1099511628211;}return hash;}
    private static bool SameNavigation(Frame previous,Frame current,TextBox? navigation)
    {
        if(navigation is not {} b)return previous.Pixels.AsSpan().SequenceEqual(current.Pixels);
        int left=Math.Clamp((int)(b.Left*current.Width)-3,0,current.Width),right=Math.Clamp((int)Math.Ceiling(b.Right*current.Width)+3,left,current.Width);
        int top=Math.Clamp((int)(b.Top*current.Height)-3,0,current.Height),bottom=Math.Clamp((int)Math.Ceiling(b.Bottom*current.Height)+3,top,current.Height);
        for(int y=top;y<bottom;y++)if(!previous.Pixels.AsSpan(y*previous.Stride+left*4,(right-left)*4).SequenceEqual(current.Pixels.AsSpan(y*current.Stride+left*4,(right-left)*4)))return false;
        return right>left&&bottom>top;
    }
    private static bool HeaderHasInk(Frame frame)
    {
        // Uniform frames used during loading have no navigation to OCR. Real headers
        // are inspected only while a plausible map card is being processed.
        int min=255,max=0;for(int y=0;y<frame.Height*SceneHeaderHeight;y+=Math.Max(1,frame.Height/40))for(int x=0;x<frame.Width;x+=Math.Max(1,frame.Width/80)){int at=y*frame.Stride+x*4;int v=(frame.Pixels[at]+frame.Pixels[at+1]+frame.Pixels[at+2])/3;min=Math.Min(min,v);max=Math.Max(max,v);}return max-min>45;
    }
    private bool CurrentMapCardStillVisible(Frame frame)
    {
        (Frame crop, TextBox box)[] recent;
        var at=now();
        lock(gate)recent=states.Where(s=>s.Area.Kind==ReadingAreaKind.MapCard&&s.ProvenMapCrop is not null&&
            s.FullWidth==frame.Width&&s.FullHeight==frame.Height&&at-s.MapProofAt<800)
            .Select(s=>(s.ProvenMapCrop!,s.SourceBounds)).ToArray();
        foreach(var (prior,box) in recent){
            int left=(int)Math.Round(box.Left*frame.Width),top=(int)Math.Round(box.Top*frame.Height);
            if(left<0||top<0||left+prior.Width>frame.Width||top+prior.Height>frame.Height)continue;
            int bytes=prior.Width*4,y=0;
            while(y<prior.Height&&prior.Pixels.AsSpan(y*prior.Stride,bytes)
                .SequenceEqual(frame.Pixels.AsSpan((top+y)*frame.Stride+left*4,bytes)))y++;
            if(y==prior.Height)return true;
        }
        return false;
    }

    private void ClearStalePauseMenu()
    {
        State[] stale;
        lock(gate)stale=states.Where(s=>s.Area.Kind==ReadingAreaKind.Menu&&s.Area.AutoDetect&&
            (s.Visible||s.Candidate.Length>0)&&!MapSceneEvidence.Present(s.SourceReading)&&!MenuReading.IsRobberies(s.SourceReading)&&
            (MenuReading.SettingsPage(s.SourceReading)||MenuReading.IsCheats(s.SourceReading)||
                s.SourceReading.Lines.Any(l=>l.Box is {Top:<.18}&&l.Text.Trim().Equals("PHOTO STUDIO",StringComparison.OrdinalIgnoreCase)))).ToArray();
        foreach(var old in stale)ClearConflicting(old,"ظهرت بطاقة الخريطة؛ أُزيلت القائمة السابقة.");
    }
    private void ClearPhoneOwners(){State[] owners;lock(gate)owners=states.Where(s=>s.Area.Kind==ReadingAreaKind.Phone&&(s.Visible||s.OwnedMessages is not null||s.Candidate.Length>0)).ToArray();foreach(var owner in owners)ClearConflicting(owner);}
    private void ClearWeakPhoneOwners(Reading reading,TextBox source){State[] weak;lock(gate)weak=states.Where(s=>s.Area.Kind==ReadingAreaKind.Phone&&!s.StrongPhone&&s.PhoneBounds is {} bounds&&s.OwnedMessages is {} panel&&reading.Lines.Any(line=>line.Box is {} b&&Key(line.Text).Length>=12&&panel.Cells.Any(c=>Intersection(b.PlacedIn(source),c.Box.PlacedIn(bounds))>=.5&&(Key(c.Source).Contains(Key(line.Text),StringComparison.Ordinal)||TextMatch.IsSimilar(Key(c.Source),Key(line.Text),.90))))).ToArray();foreach(var s in weak)ClearConflicting(s);}
    private static TextBox Bounds(CropRegion region)=>new(region.Left,region.Top,region.Right,region.Bottom);
    private bool MapOwnsReading(Reading input,TextBox source,bool strongOnly=false)
    {
        lock(gate)return states.Any(s=>s.Area.Kind==ReadingAreaKind.MapCard&&now()-s.MapEvidenceAt<1800&&(!strongOnly||now()-s.MapProofAt<900)&&
            s.SourceReading.Lines.Any(map=>map.Box is {} mb&&input.Lines.Any(line=>line.Box is {} b&&
                Intersection(b.PlacedIn(source),mb.PlacedIn(s.SourceBounds))>=.65&&MatchesMapText(map.Text,line.Text))));
    }

    private static bool MatchesMapText(string map,string reading)
    {
        string left=Key(map),right=Key(reading);
        return right.Length>=5&&(left==right||right.Length>=12&&
            (left.Contains(right,StringComparison.Ordinal)||TextMatch.IsSimilar(left,right,.92)));
    }

    private void ReleaseMapConflicts()
    {
        State[] overlaps;
        lock(gate)overlaps=states.Where(s=>(s.Area.Kind is ReadingAreaKind.Instructions or ReadingAreaKind.Menu or ReadingAreaKind.Notification)&&s.Candidate.Length>0).ToArray();
        foreach(var state in overlaps)
            if(MapOwnsReading(state.SourceReading,state.SourceBounds,state.Area.Kind==ReadingAreaKind.Notification))ClearConflicting(state);
    }
    private bool HasRecentPhoneProof(){lock(gate)return states.Any(s=>s.Area.Kind==ReadingAreaKind.Phone&&s.StrongPhone&&s.Misses==0&&s.OwnedMessages is not null&&now()-s.PhoneVerifiedAt<900);}
    private bool OutsideVerifiedPhone(State candidate)
    {
        lock(gate){var roi=candidate.Area.Source;return states.Any(other=>other!=candidate&&other.Area.Kind==ReadingAreaKind.Phone&&!other.Area.Independent&&other.Area.AutoDetect&&other.Misses==0&&now()-other.PhoneVerifiedAt<900&&other.OwnedMessages is {Cells.Count:>0} panel&&other.PhoneBounds is {} bounds&&
            Outside(panel.Cells.Select(c=>c.Box.PlacedIn(bounds)).Aggregate((a,b)=>a.Union(b)),roi));}
        static bool Outside(TextBox phone,CropRegion roi){double common=Math.Max(0,Math.Min(phone.Right,roi.Right)-Math.Max(phone.Left,roi.Left))*Math.Max(0,Math.Min(phone.Bottom,roi.Bottom)-Math.Max(phone.Top,roi.Top));double area=Math.Max(.000001,(phone.Right-phone.Left)*(phone.Bottom-phone.Top));return common/area<.70;}
    }
    private bool SuppressDuplicate(State state,PanelLayout panel,TextBox source)
    {
        if(state.Area.Kind==ReadingAreaKind.Phone&&!state.Area.Independent)return SuppressOtherPhoneCards(state);
        State[] matches;State winner;
        static IEnumerable<PanelCell> Body(PanelLayout p)=>p.Cells.Any(c=>!c.Heading)?p.Cells.Where(c=>!c.Heading):p.Cells;
        lock(gate){
            matches=states.Where(other=>other!=state&&other.Area.Kind==state.Area.Kind&&other.PhoneBounds is {} bounds&&other.OwnedMessages is {} existing&&now()-other.PhoneVerifiedAt<=1800&&Intersection(source,bounds)>.65&&Body(panel).Any(c=>Body(existing).Any(n=>PhonePanelTracker.Same(n,c)))).Append(state).ToArray();
            winner=matches.OrderBy(s=>(s.Area.Source.Right-s.Area.Source.Left)*(s.Area.Source.Bottom-s.Area.Source.Top)).ThenBy(s=>states.IndexOf(s)).First();
        }
        foreach(var loser in matches.Where(s=>s!=winner))ClearConflicting(loser);
        if(winner==state)return false;
        Status?.Invoke(state.Area.Id,"المحادثة نفسها تقرؤها بطاقة أدق؛ مُنع عرضها مرتين.");return true;
    }

    private bool SuppressOtherPhoneCards(State state)
    {
        State winner;State[] losers;
        // OCR fragmentation is not completeness. Counting cells made seven
        // short fragments evict one fully read long bubble and cancel its API call.
        static int Score(State candidate){var panel=candidate.OwnedMessages!;return panel.Cells.Where(PhonePanelTracker.Body).DistinctBy(c=>Key(c.Source)).Sum(c=>c.Source.Count(char.IsLetterOrDigit))+(panel.Cells.Any(c=>c.Heading)?40:0);}
        lock(gate){
            // There is one in-game handset. Different crops can have no identical OCR text at
            // all: select a complete reading, rather than requiring matching partial messages.
            winner=states.Where(s=>s.Area.Kind==ReadingAreaKind.Phone&&!s.Area.Independent&&s.OwnedMessages is not null&&now()-s.PhoneVerifiedAt<=Math.Min(1800,Math.Max(800,s.Area.IntervalMs*2)))
                .OrderByDescending(Score).ThenBy(s=>(s.Area.Source.Right-s.Area.Source.Left)*(s.Area.Source.Bottom-s.Area.Source.Top)).ThenBy(s=>states.IndexOf(s)).FirstOrDefault()??state;
            if(phoneOwner is {} owner&&states.Contains(owner)&&owner.OwnedMessages is not null&&owner.Misses==0&&now()-owner.PhoneVerifiedAt<1200&&Score(owner)>=Score(winner)*.80
                &&(winner.Area.Source.Right-winner.Area.Source.Left)*(winner.Area.Source.Bottom-winner.Area.Source.Top)>=(owner.Area.Source.Right-owner.Area.Source.Left)*(owner.Area.Source.Bottom-owner.Area.Source.Top)*.80)winner=owner;
            phoneOwner=winner;
            losers=states.Where(s=>s!=winner&&s.Area.Kind==ReadingAreaKind.Phone&&!s.Area.Independent&&(s.Visible||s.Candidate.Length>0||s.OwnedMessages is not null)).ToArray();
        }
        foreach(var loser in losers)ClearConflicting(loser);
        if(winner==state)return false;
        Status?.Invoke(state.Area.Id,"الجوال ظاهر عبر بطاقة أخرى بقراءة أكمل؛ مُنع تداخل الفقاعات.");return true;
    }

    private static double Intersection(TextBox a,TextBox b){var overlap=Math.Max(0,Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left))*Math.Max(0,Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top));var smaller=Math.Max(.000001,Math.Min((a.Right-a.Left)*(a.Bottom-a.Top),(b.Right-b.Left)*(b.Bottom-b.Top)));return overlap/smaller;}
    private bool IncomingNotification(State state,Frame crop,Reading reading,TextBox source,Frame fullFrame)
    {
        if(reading.Box is not {} local)return false;var box=local.PlacedIn(source);
        if(box.Top<.48)return false;
        State[] notices;lock(gate)notices=states.Where(other=>other.Area.Kind==ReadingAreaKind.Notification).ToArray();
        foreach(var notice in notices){
            var region=notice.Area.Source;
            var noticeFrame=RegionCropper.Crop(fullFrame,region);
            var detected=SpatialText.FindMessage(noticeFrame)??SpatialText.FindCompactMessage(noticeFrame)??SpatialText.FindExtendedMessage(noticeFrame);
            // A saved search area is not positive evidence that a notice exists.
            if(detected is not {} card)continue;
            var bounds=Bounds(card).PlacedIn(Bounds(region));
            double overlap=Math.Max(0,Math.Min(box.Right,bounds.Right)-Math.Max(box.Left,bounds.Left))*Math.Max(0,Math.Min(box.Bottom,bounds.Bottom)-Math.Max(box.Top,bounds.Top));
            // Text can wrap or touch the card edge; its aspect ratio does not
            // determine whether this is a notification.
            if(overlap<(box.Right-box.Left)*(box.Bottom-box.Top)*.8)continue;
            if(NotificationReadingEvidence.Accepts(crop,reading,boundedCard:true))return true;
        }
        return false;
    }

    private bool ResolveNotificationOverlap(State state,PanelLayout panel,TextBox bounds)
    {
        State[] conflicts;
        lock(gate){
            conflicts=states.Where(other=>other!=state
                &&other.Area.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification
                &&other.Area.Kind!=state.Area.Kind&&other.PhoneBounds is {} previous
                &&other.OwnedMessages is {} existing&&now()-other.PhoneVerifiedAt<=1800
                &&panel.Cells.Where(c=>!c.Heading).Any(cell=>existing.Cells.Where(c=>!c.Heading).Any(old=>
                    Intersection(cell.Box.PlacedIn(bounds),old.Box.PlacedIn(previous))>=.8))).ToArray();
        }
        if(conflicts.Length==0)return false;
        // The small incoming card owns its message; a broad handset ROI must not
        // show another copy in the middle of the screen. Separate real messages
        // with the same wording remain independent because geometry must match.
        if(state.Area.Kind==ReadingAreaKind.Notification){foreach(var other in conflicts)ClearConflicting(other);return false;}
        ClearConflicting(state);return true;
    }
    public Reading WithoutInstructionText(Reading input,TextBox source){lock(gate){var objectives=states.Where(s=>s.Area.Kind==ReadingAreaKind.Instructions&&s.Candidate.Length>0&&now()-s.Seen<900).ToArray();return new(input.Lines.Where(line=>PhoneReadingEvidence.IsDialogue(line.Text)||line.Box is not {} b||!objectives.Any(s=>s.SourceReading.SubtitleBlock(new(s.Area.Source.Left,s.Area.Source.Top,s.Area.Source.Right,s.Area.Source.Bottom)).Lines.Any(l=>l.Box is {} lb&&Key(l.Text).Length>=8&&Key(l.Text)==Key(line.Text)&&Intersection(b.PlacedIn(source),lb.PlacedIn(new(s.Area.Source.Left,s.Area.Source.Top,s.Area.Source.Right,s.Area.Source.Bottom)))>=.8))));}}
    public Reading WithoutPhoneText(Reading input,TextBox dialogueArea)=>WithoutMessageText(input,dialogueArea);
    public Reading WithoutMessageText(Reading input,TextBox dialogueArea,bool preserveDialogue=true,bool verifiedOnly=false,bool requireTextMatch=false)
    {
        lock(gate){
            var phones=states.Where(s=>(!verifiedOnly||s.Area.Kind==ReadingAreaKind.Notification||s.StrongPhone)&&s.Area.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification&&s.PhoneBounds is not null&&s.Misses==0&&now()-s.PhoneVerifiedAt<=900&&s.OwnedMessages is not null).ToArray();
            if(phones.Length==0)return input;
            return new Reading(input.Lines.Where(line=>{
                var namedDialogue=preserveDialogue&&PhoneReadingEvidence.IsDialogue(line.Text);
                if(line.Box is not {} local)return true;var box=local.PlacedIn(dialogueArea);
                foreach(var phone in phones){
                    var bounds=phone.PhoneBounds!.Value;var text=TextMatch.Normalize(line.Text);
                    if(namedDialogue){
                        var body=TextMatch.Normalize(CaptionAppearance.SplitSpeaker(line.Text).Body);
                        if(body.Length<8||!phone.OwnedMessages!.Cells.Any(c=>Intersection(box,c.Box.PlacedIn(bounds))>=.65&&TextMatch.Normalize(CaptionAppearance.SplitSpeaker(c.Source).Body)==body))continue;
                    }

                    if(text.Length<5||Intersection(box,bounds)<.8)continue;
                    foreach(var cell in phone.OwnedMessages!.Cells){
                        string key=TextMatch.Normalize(cell.Source);
                        bool match=key==text||text.Length>=8&&key.Contains(text,StringComparison.Ordinal)||TextMatch.IsSimilar(key,text,.94);
                        if(!requireTextMatch&&match)return false;
                        var cellBox=cell.Box.PlacedIn(bounds);
                        double common=Math.Max(0,Math.Min(cellBox.Right,box.Right)-Math.Max(cellBox.Left,box.Left))*
                            Math.Max(0,Math.Min(cellBox.Bottom,box.Bottom)-Math.Max(cellBox.Top,box.Top));
                        double coverage=common/Math.Max(.000001,(box.Right-box.Left)*(box.Bottom-box.Top));
                        if(coverage>=.65&&(match||!requireTextMatch))return false;
                    }
                }
                return true;
            }));
        }
    }
    private void ReleaseConflictingOwners(State owner)
    {
        State[] pending;lock(gate)pending=states.Where(s=>(owner.StrongPhone||s.Area.Kind==ReadingAreaKind.Menu)&&s.Area.Kind is ReadingAreaKind.Instructions or ReadingAreaKind.MapCard or ReadingAreaKind.Menu&&s.Candidate.Length>0&&!(s.Area.Kind==ReadingAreaKind.MapCard&&now()-s.MapProofAt<1800)).ToArray();
        foreach(var other in pending){
            Reading input;lock(gate)input=other.SourceReading.Lines.Count>0?other.SourceReading:other.Panel is {} panel?new Reading(panel.Cells.Select(c=>new TextLine(c.Source,c.Box))):new Reading([new TextLine(other.Candidate,new(0,0,1,1))]);
            var source=other.Area.Source;
            if(input.Lines.Count>0&&WithoutMessageText(input,new(source.Left,source.Top,source.Right,source.Bottom),false,verifiedOnly:true,requireTextMatch:other.Area.Kind is ReadingAreaKind.MapCard or ReadingAreaKind.Menu).Lines.Count==0)ClearConflicting(other);
        }
    }
    private void ClearConflicting(State s,string reason="النص تابع لمنطقة أخرى؛ مُنع العرض المكرر.")
    {
        AreaCaption? clear=null;CancellationTokenSource? cancel;
        lock(gate){
            cancel=s.ActiveTranslation;var hadContent=s.Visible||s.Candidate.Length>0;
            s.Visible=s.ConfirmPhone=s.StrongPhone=false;s.Candidate=s.Sent=s.LastResult="";
            s.LastPanel=s.LastSourcePanel=s.Panel=s.OwnedMessages=null;s.PhoneBounds=null;
            s.MapEvidenceAt=s.MapProofAt=s.MapFallbackAt=long.MinValue/2;s.PrioritizeMapRead=false;
            s.RecoveredMap=null;s.ProvenMapCrop=null;s.ProvenMapReading=null;s.ConfirmedMapTitle=null;s.Phone.Reset();s.Generation++;
            if(hadContent){s.Revision++;clear=Make(s,"",true);}
        }
        try{cancel?.Cancel();}catch(ObjectDisposedException){}
        Status?.Invoke(s.Area.Id,reason);
        if(clear is not null){Trace?.Invoke(new(s.Area.Id,s.Area.Name,"","","scene_clear",Error:reason));Caption?.Invoke(clear);}
    }

    private static string? MapTitle(PanelLayout? panel)
    {
        if(panel is not {Kind:"map"}||!panel.Cells.Any(c=>!c.Heading&&Key(StyledAreaText.Plain(c.Source)).Length>=12))return null;
        var title=panel.Cells.Where(c=>c.Heading).OrderBy(c=>c.Box.Top).FirstOrDefault();
        if(title is null)return null;
        var key=Key(StyledAreaText.Plain(title.Source));
        return key.Length>=8&&key.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=2?key:null;
    }

    private static string? PlainMapTitle(Reading reading)
    {
        var heading=reading.Lines.OrderBy(l=>l.Box?.Top??1).FirstOrDefault();
        if(heading?.Box is not {} b||b.Top>.45||!SourceCardLayout.MapHeading(heading.Text))return null;
        var key=Key(heading.Text);
        return key.Length>=8&&key.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=2&&
            reading.Lines.Any(l=>l.Box is {} row&&row.Top>=b.Bottom-.005&&l.Text.Any(char.IsLower)&&
                l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=5)?key:null;
    }

    internal static bool ConfirmedMapSelectionChange(PanelLayout? previous,PanelLayout? next)=>
        MapTitle(previous) is {} a&&MapTitle(next) is {} b&&!TextMatch.IsSimilar(a,b,.78);

    internal static bool SameMapProse(PanelLayout? previous,PanelLayout? next)
    {
        if(previous is not {Kind:"map"}||next is not {Kind:"map"})return false;
        var a=MapTitle(previous);var b=MapTitle(next);
        if(a is null&&b is null||a is not null&&b is not null&&!TextMatch.IsSimilar(a,b,.90))return false;
        static string Body(PanelLayout panel)=>Key(string.Join(" ",panel.Cells
            .Where(c=>!c.Heading).OrderBy(c=>c.Box.Top).Select(c=>StyledAreaText.Plain(c.Source)))).Replace(" ","");
        var older=Body(previous);var newer=Body(next);
        // A new count (for example 11/19 -> 12/19) is actual progress, not OCR wrapping.
        return older.Length>=24&&newer.Length>=24&&older.Where(char.IsDigit).SequenceEqual(newer.Where(char.IsDigit))&&
            TextMatch.IsSimilar(older,newer,a==b?.92:.97);
    }

    private static bool MapReadOnlyChangedLayout(PanelLayout? oldSource,PanelLayout? current,PanelLayout? oldDisplay)
    {
        if(!SameMapProse(oldSource,current)||oldDisplay is not {Kind:"map"})return false;
        bool Displayed(PanelCell source)=>oldDisplay.Cells.Any(d=>Key(d.Source)==Key(source.Source)&&!string.IsNullOrWhiteSpace(d.Text));
        // A translated body alone is not a complete map card. A previously
        // rejected or newly recovered title must be allowed to retry and emit.
        return oldSource!.Cells.All(Displayed)&&current!.Cells.Where(c=>c.Heading).All(Displayed);
    }

    private void Observe(State s,string text,PanelLayout? panel,Frame frame,bool confirmedMapSwitch=false,bool confirmedNotice=false,bool confirmedCheats=false)
    {
        AreaCaption? clear=null,renewed=null;CancellationTokenSource? cancelled=null;bool start=false;
        lock(gate)
        {
            if(disposed||!states.Contains(s))return;
            var at=now();
            if(text.Length<2)
            {
                if(s.Misses==0)s.MissingSince=at;
                var gone=s.Area.Kind is ReadingAreaKind.Menu or ReadingAreaKind.Controls or ReadingAreaKind.MapCard?Math.Min(250,timing.GoneMs):s.Area.Kind==ReadingAreaKind.Notification?Math.Max(timing.GoneMs,s.Area.Appearance?.NotificationHoldMs??1200):s.Area.Kind==ReadingAreaKind.Phone?Math.Max(900,timing.GoneMs):timing.GoneMs;
                if((s.Visible||s.Candidate.Length>0)&&++s.Misses>=2&&at-s.MissingSince>=gone){cancelled=s.ActiveTranslation;s.Visible=false;s.Sent="";s.Candidate="";s.LastResult="";s.LastPanel=s.LastSourcePanel=null;s.PanelFrame=null;s.OwnedMessages=null;s.PhoneBounds=null;s.StrongPhone=s.ConfirmPhone=false;s.MapEvidenceAt=s.MapProofAt=s.MapFallbackAt=long.MinValue/2;s.PrioritizeMapRead=false;s.RecoveredMap=null;s.ProvenMapCrop=null;s.ProvenMapReading=null;s.ConfirmedMapTitle=null;s.Phone.Reset();s.Generation++;s.Revision++;clear=Make(s,"",true);}
            }
            else
            {
                s.Misses=0;s.Seen=at;
                if(s.Area.Kind==ReadingAreaKind.Notification&&s.Panel is {Kind:"notification"} previous&&panel is {Kind:"notification"} incoming&&
                    previous.Cells.Any(c=>!c.Heading&&NotificationReadingEvidence.IsBody(c.Source))&&
                    incoming.Cells.Any(c=>!c.Heading&&NotificationReadingEvidence.IsBody(c.Source))&&
                    !incoming.Cells.Where(c=>!c.Heading).Any(c=>previous.Cells.Any(p=>!p.Heading&&PhonePanelTracker.Same(p,c)))){
                    cancelled=s.ActiveTranslation;s.Generation++;s.Sent=s.Candidate=s.LastResult="";s.LastPanel=s.LastSourcePanel=null;
                    if(s.Visible){s.Visible=false;clear=Make(s,"",true);}
                }
                s.Panel=panel;s.PanelFrame=frame;
                if(!TextMatch.IsSimilar(TextMatch.Normalize(text),TextMatch.Normalize(s.Candidate),.94)||s.Failures>0&&Key(text)!=Key(s.Candidate))
                {s.Candidate=text;s.Since=at;s.RetryAt=0;s.Failures=0;s.TranslationError="";s.ConfirmNotification=s.Area.Kind==ReadingAreaKind.Notification;}
                var cellsChanged=panel is not null&&s.LastSourcePanel is not null&&(!panel.Cells.Select(c=>c.Source).SequenceEqual(s.LastSourcePanel.Cells.Select(c=>c.Source))||MapOverlayMoved(s.Area,panel,s.LastSourcePanel)||s.Area.UsesMapOverlay&&SourceMoved(s));

                bool layoutNoise=s.Area.Kind==ReadingAreaKind.MapCard&&s.Visible&&
                    MapReadOnlyChangedLayout(s.LastSourcePanel,panel,s.LastPanel)&&
                    (!s.Area.UsesMapOverlay||!SignificantMapMotion(s));
                if(!layoutNoise&&(s.Area.Kind==ReadingAreaKind.Tip||confirmedMapSwitch||confirmedNotice||confirmedCheats||s.PrioritizeMapRead||at-s.Since>=timing.SettleMs||(panel is {Cells.Count:>0}?panel.Cells.All(c=>s.Cache.ContainsKey(Key(c.Source))):s.Cache.ContainsKey(Key(text))))&&(s.Candidate!=s.Sent||cellsChanged)&&!s.Busy&&at>=s.RetryAt){s.Busy=true;start=true;s.PrioritizeMapRead=false;}
                if(s.Visible&&s.LastResult.Length>0&&(SharesVisibleContent(s.LastPanel,s.Panel,s.Sent==s.Candidate)||s.Area.Kind==ReadingAreaKind.MapCard&&SameMapProse(s.LastSourcePanel,panel))&&at-s.LastEmit>=s.Area.DurationMs/2){s.LastEmit=at;s.Revision++;renewed=Make(s,s.LastResult) with{Panel=s.LastPanel,Appearance=Presentation(s.Area,s.LastPanel),MapMask=s.Area.UsesMapOverlay};}
            }
        }
        try{cancelled?.Cancel();}catch(ObjectDisposedException){}
        if(clear is not null){Trace?.Invoke(new(s.Area.Id,s.Area.Name,"[source gone]","","cleared"));Caption?.Invoke(clear);}if(renewed is not null)Caption?.Invoke(renewed);
        if(start)_=Task.Run(()=>Translate(s));
    }

    private static bool SignificantMapMotion(State s)=>
        Math.Abs(s.SourceBounds.Left-s.DisplayedSourceBounds.Left)*s.FullWidth>5||
        Math.Abs(s.SourceBounds.Top-s.DisplayedSourceBounds.Top)*s.FullHeight>5;

    private static bool SourceMoved(State state)=>Math.Abs(state.SourceBounds.Left-state.DisplayedSourceBounds.Left)*state.FullWidth>1||
        Math.Abs(state.SourceBounds.Top-state.DisplayedSourceBounds.Top)*state.FullHeight>1;

    private static bool MapOverlayMoved(ReadingArea area,PanelLayout panel,PanelLayout previous)=>
        (area.UsesMapOverlay||area.UsesSpatialLabels)&&(panel.Width!=previous.Width||panel.Height!=previous.Height||
            !panel.Cells.Select(c=>c.Box).SequenceEqual(previous.Cells.Select(c=>c.Box)));

    private static bool SharesVisibleContent(PanelLayout? previous,PanelLayout? next,bool sameText)
    {
        if(previous is null||next is null)return sameText;
        var body=previous.Cells.Where(c=>!c.Heading).ToArray();if(body.Length==0)body=previous.Cells.ToArray();
        return body.Any(c=>!string.IsNullOrWhiteSpace(c.Text)&&next.Cells.Any(n=>Key(c.Source)==Key(n.Source)));
    }

    private void PublishCached(State s,long generation,bool final,string originalSource)
    {
        AreaCaption? caption=null;AreaTrace? trace=null;string? finalStatus=null;
        PanelLayout? panel,rawPanel,oldDisplay,oldSource;Frame? frame;Reading reading;ReadingArea area;TextBox sourceBounds;CropRegion? output;int fullWidth,fullHeight;string candidate,result;bool emit,partial;
        lock(gate)
        {
            if(disposed||!states.Contains(s)||s.Generation!=generation||s.Candidate.Length==0)return;
            rawPanel=panel=s.Panel;frame=s.PanelFrame;reading=s.SourceReading;area=s.Area;sourceBounds=s.SourceBounds;output=s.Output;fullWidth=s.FullWidth;fullHeight=s.FullHeight;candidate=s.Candidate;oldDisplay=s.LastPanel;oldSource=s.LastSourcePanel;
            var plainMap=panel is null&&s.Area.Kind==ReadingAreaKind.MapCard;
            partial=panel is not null?panel.Cells.Any(c=>(!s.Cache.TryGetValue(Key(c.Source),out var value)||string.IsNullOrWhiteSpace(value))&&!(panel.Kind=="phone"&&PhoneHeadingText(c) is not null)):plainMap&&Pieces(s,s.Candidate,null).Any(c=>!s.Cache.TryGetValue(Key(c),out var value)||string.IsNullOrWhiteSpace(value));
            if(panel is not null){panel=panel with{Cells=panel.Cells.Select(c=>{var value=VisibleCellTranslation(c,s.Cache,s.LastSourcePanel,s.LastPanel,panel.Kind=="phone");return panel.Kind=="map"?SourceCardLayout.Translated(c,value):c with{Text=panel.Kind=="controls"?ControlPrompts.Display(c.Source,value,c.Role=="control-image"):value};}).ToArray()};}
            result=panel is {Cells.Count:>0}?string.Join("\n",panel.Cells.Select(c=>c.Text)):plainMap?string.Join("\n",Pieces(s,s.Candidate,null).Select(p=>s.Cache.GetValueOrDefault(Key(p),"")).Where(t=>t.Length>0)):s.Cache.GetValueOrDefault(Key(s.Candidate),"");
            if(final){
                if(s.Candidate!=originalSource){s.Sent="";s.RetryAt=0;}
                else if(partial||string.IsNullOrWhiteSpace(result)){s.Sent="";s.Failures++;s.RetryAt=now()+Math.Min(8000,1000*(1<<Math.Min(3,s.Failures-1)));}
                else {s.Sent=s.Candidate;s.Failures=0;s.TranslationError="";}
                if(partial||string.IsNullOrWhiteSpace(result)){
                    int translated=panel?.Cells.Count(c=>!string.IsNullOrWhiteSpace(c.Text))??(plainMap?Pieces(s,s.Candidate,null).Count(p=>s.Cache.TryGetValue(Key(p),out var v)&&v.Length>0):result.Length>0?1:0);
                    finalStatus=translated>0?$"تُعرض {translated} أجزاء · بعض الأجزاء لم تُقبل؛ المحاولة التالية تلقائية.":"قُرئ النص، لكن ناتج ترجمته لم يُقبل؛ المحاولة التالية تلقائية.";
                }
            }
            bool keepMap=area.Kind==ReadingAreaKind.MapCard&&
                MapReadOnlyChangedLayout(oldSource,rawPanel,oldDisplay)&&
                (!area.UsesMapOverlay||!SignificantMapMotion(s));
            var colorsChanged=panel is not null&&s.LastSourcePanel is not null&&!panel.Cells.Select(c=>(c.Background,c.Foreground)).SequenceEqual(s.LastSourcePanel.Cells.Select(c=>(c.Background,c.Foreground)));
            emit=!keepMap&&!string.IsNullOrWhiteSpace(result)&&(area.UsesMapOverlay&&SourceMoved(s)||colorsChanged||(rawPanel is not null&&oldSource is not null&&MapOverlayMoved(area,rawPanel,oldSource))||result!=s.LastResult||panel is not null&&s.LastSourcePanel is not null&&!panel.Cells.Select(c=>Key(c.Source)).SequenceEqual(s.LastSourcePanel.Cells.Select(c=>Key(c.Source))));
        }
        // Bitmap cleanup, PNG compression and text reflow must never hold the
        // lock used by WithoutMessageText on the main dialogue reading path.
        if(emit){
            if(area.Kind==ReadingAreaKind.Instructions){var layout=MissionCaptionLayout.Arrange(area,candidate,result,fullWidth,fullHeight);output=layout.Output;if(area.Structured)panel=layout.Panel;}
            if(panel is {Kind:"notification"}){
                var body=panel.Cells.Where(c=>!c.Heading).ToArray();if(body.Length==0)body=panel.Cells.ToArray();if(!body.Any(c=>!string.IsNullOrWhiteSpace(c.Text)))return;
                if(body.Any(c=>string.IsNullOrWhiteSpace(c.Text))&&!final)return;
                if(area.AutoDetect&&!area.ManualOutput&&TipReading.PlaceNotice(panel,sourceBounds,fullWidth,fullHeight,area.FontSize,
                    area.Appearance?.MatchSize!=false,below:area.Appearance?.Position=="below") is {} adjacentNotice)
                {
                    (panel,output)=adjacentNotice;
                }
                else{
                    var o=area.PresentationOutput();panel=frame is not null&&reading.Lines.Any(l=>l.Words is {Count:>0})?notificationLayout(frame,reading,panel):SpatialText.TrimNotification(panel);
                    var fitted=Math.Min(1,Math.Min((o.Right-o.Left)*fullWidth/panel.Width,(o.Bottom-o.Top)*fullHeight/panel.Height));output=new(o.Top,o.Top+panel.Height*fitted/fullHeight,o.Right-panel.Width*fitted/fullWidth,o.Right);
                }
            }
            if(panel is {Kind:"phone"}){
                if(!panel.Cells.Where(PhonePanelTracker.Body).Any(c=>!string.IsNullOrWhiteSpace(c.Text)))return;
                var o=output??area.PresentationOutput();double scale=Math.Max(.01,Math.Min((o.Right-o.Left)*fullWidth/panel.Width,(o.Bottom-o.Top)*fullHeight/panel.Height));
                if(oldDisplay is {Kind:"phone"} previous&&oldSource is {} raw&&panel.Cells.Count==raw.Cells.Count&&panel.Cells.Select((c,i)=>Key(raw.Cells[i].Source)==Key(c.Source)).All(same=>same)&&!panel.Cells.Where((c,i)=>previous.Cells[i].Text.Length>0&&c.Text.Length>previous.Cells[i].Text.Length+2).Any())panel=panel with{Width=previous.Width,Height=previous.Height,Cells=panel.Cells.Select((c,i)=>c with{Box=previous.Cells[i].Box,LineHeight=previous.Cells[i].LineHeight}).ToArray()};
                else panel=SpatialText.ReflowPhone(panel,area.Appearance?.MatchSize==false?area.FontSize*fullWidth/1920d/scale:null);
            }
            if(!area.ManualOutput&&area.Kind==ReadingAreaKind.Tip&&frame is not null&&reading.Lines.FirstOrDefault() is {} tip){
                var adjacent=TipReading.Arrange(frame,tip,sourceBounds,result,fullWidth,fullHeight,area.Appearance?.Position=="above");
                if(adjacent is null)return;
                (panel,output)=adjacent.Value;
            }
            if(area.UsesMapOverlay&&panel is not null){
                // Match the exact pixel rectangle passed to OCR, including fractional saved bounds.
                var left=(int)Math.Round(sourceBounds.Left*fullWidth);
                var top=(int)Math.Round(sourceBounds.Top*fullHeight);
                output=new(top/(double)fullHeight,(top+panel.Height)/(double)fullHeight,
                    left/(double)fullWidth,(left+panel.Width)/(double)fullWidth);
                if(!final&&panel.Cells.Any(cell=>string.IsNullOrWhiteSpace(cell.Text)))return;
                panel=SourceCardLayout.MaskMapText(panel);
            }
            else if(area.UsesSpatialLabels&&panel?.Kind=="map")output=new(0,1,0,1);
            else if(area.Kind==ReadingAreaKind.MapCard&&panel is {Kind:"map"}&&frame is not null){
                var o=area.PresentationOutput();int width=Math.Max(24,(int)Math.Round((o.Right-o.Left)*fullWidth)),height=Math.Max(16,(int)Math.Round((o.Bottom-o.Top)*fullHeight));
                var bodyFonts=panel.Cells.Where(c=>!c.Heading&&c.Role.Length==0).Select(c=>c.LineHeight*panel.Height).Order().ToArray();
                double font=area.Appearance?.MatchSize==false?area.FontSize*fullWidth/1920d:bodyFonts.Length>0?bodyFonts[bodyFonts.Length/2]:area.FontSize*fullWidth/1920d;
                panel=SourceCardLayout.ArrangeMap(frame,reading,panel,width,height,Math.Max(6,font),area.Background);output=o;
            }
            if(area.ManualOutput)output=area.Output;
            lock(gate){
                if(disposed||!states.Contains(s)||s.Generation!=generation||s.Candidate!=candidate||!(s.Panel?.Cells.Select(c=>Key(c.Source))??[]).SequenceEqual(rawPanel?.Cells.Select(c=>Key(c.Source))??[]))return;
                s.Output=output;s.DisplayedSourceBounds=sourceBounds;s.LastResult=result;s.LastSourcePanel=rawPanel;s.LastPanel=panel;s.LastEmit=now();s.Visible=true;s.Revision++;
                caption=Make(s,result) with{Panel=panel,Appearance=Presentation(area,panel),MapMask=area.UsesMapOverlay};
                trace=new(s.Area.Id,s.Area.Name,string.Join("\n",candidate.Split('\n').Select(StyledAreaText.Plain)),result,partial?"partial":"shown",(int)Math.Clamp(now()-s.Since,0,int.MaxValue));
            }
        }
        if(caption is not null){Status?.Invoke(s.Area.Id,$"تُعرض الترجمة · {caption.Panel?.Cells.Count(c=>!string.IsNullOrWhiteSpace(c.Text))??1} أجزاء");Caption?.Invoke(caption);}
        if(trace is not null)Trace?.Invoke(trace);
        if(finalStatus is not null)Status?.Invoke(s.Area.Id,finalStatus);
    }
    private static CaptionAppearance? Presentation(ReadingArea area,PanelLayout? panel)=>
        area.UsesSpatialLabels&&panel?.Kind=="map"?SpatialPresentation(area,panel):
        area.UsesMapOverlay&&panel?.Kind=="map"?(area.Appearance??new()) with{Backdrop="source",Outline=false,Accent=false,Align="right",Vertical="center"}:area.Kind==ReadingAreaKind.Tip?new(Font:"noto",Backdrop:"source",Align:"right",Vertical:"center",Outline:false,FadeMs:0):area.Kind==ReadingAreaKind.Notification?(area.Appearance??new()) with{Font=area.Appearance?.Font??"noto",Backdrop="source",Align="right",Vertical="center",Outline=false,Accent=false,SpeakerColors=false,FadeMs=0}:panel?.Kind=="map"?(area.Appearance??new()) with{Backdrop="source",Accent=false,Outline=false}:area.Appearance;

    private static CaptionAppearance SpatialPresentation(ReadingArea area,PanelLayout panel)
    {
        bool details=panel.Cells.Any(cell=>cell.Role=="menu-description");
        bool cover=area.SpatialStyle=="cover"&&!details;
        return (area.Appearance??new()) with{Backdrop=cover?"source":"none",Outline=!cover&&area.Appearance?.Outline!=false,
            Accent=false,Align=details?"right":"center",Vertical=details?"top":"center",Position="custom",BoldLabels=true};
    }

    private async Task Translate(State s)
    {
        string source;long generation;PanelLayout? panel;long started=now();
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        lock(gate){if(disposed||!states.Contains(s)||s.Candidate.Length==0){s.Busy=false;return;}source=s.Candidate;panel=s.Panel;generation=s.Generation;s.ActiveTranslation=cancel;}
        Trace?.Invoke(new(s.Area.Id,s.Area.Name,source,"","translating"));
        try
        {
            var pieces=Pieces(s,source,panel);
            foreach(var piece in pieces){
                var ready=s.Area.Kind==ReadingAreaKind.Controls?ControlPrompts.Ready(piece):s.Area.Kind==ReadingAreaKind.MapCard?MapFieldText.Ready(piece)??SourceCardLayout.Ready(piece):s.Area.Kind==ReadingAreaKind.Notification?NotificationReadingEvidence.Ready(piece):s.Area.Kind==ReadingAreaKind.Menu?MenuReading.Ready(piece):s.Area.Kind==ReadingAreaKind.Tip?TipReading.Ready(piece):null;ready??=reviewed?.Invoke(piece);
                if(ready is null&&panel is {Kind:"phone" or "notification"}&&panel.Cells.Any(c=>c.Heading&&Key(c.Source)==Key(piece)))ready=ArabicGameNames.Speaker(piece.Trim());
                if(ready is null&&panel is {Kind:"notification"}&&panel.Cells.FirstOrDefault(c=>c.Heading&&Key(c.Source)==Key(piece)) is {} sender)ready=PhoneHeadingText(sender,allowUppercase:true);
                if(ready is null&&saved is not null&&s.Area.Appearance?.ReviewedOnly!=true&&!StyledAreaText.IsStyled(piece)){
                    bool needsSaved;lock(gate)needsSaved=!s.Cache.ContainsKey(Key(piece));
                    if(needsSaved)ready=saved(piece);
                }
                if(ready is {Length:>0}){lock(gate){
                    var key=Key(piece);
                    if(s.Cache.Count>=128&&!s.Cache.ContainsKey(key)){
                        var visible=(s.Panel?.Cells.Select(c=>Key(c.Source))??[]).Concat(s.LastSourcePanel?.Cells.Select(c=>Key(c.Source))??[]).ToHashSet(StringComparer.Ordinal);
                        var stale=s.Cache.Keys.FirstOrDefault(k=>!visible.Contains(k));if(stale is not null)s.Cache.Remove(stale);
                    }
                    s.Cache[key]=ready;s.RejectedPieces.Remove(key);
                }}
            }
            var missing=pieces.Where(t=>{lock(gate)return !s.Cache.ContainsKey(Key(t));}).OrderBy(t=>panel is {Kind:"phone" or "notification"}&&panel.Cells.Any(c=>c.Heading&&Key(c.Source)==Key(t))?1:0).ToArray();
            // First show reusable cells. Each small batch is published immediately; a slow last message
            // or a rejected English cell must not hide the rest of the phone conversation.
            PublishCached(s,generation,false,source);
            int batchSize=s.Area.Kind==ReadingAreaKind.Phone&&translator.BatchesTransport?Math.Clamp(translator.PreferredBatchSize,1,4)
                :s.Area.Kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification?1:Math.Clamp(translator.PreferredBatchSize,1,4);
            // Long phone paragraphs use sentence transport immediately through
            // the same provider/model and Arabic guard, rather than waiting for
            // a rejected whole-paragraph batch and a delayed retry.
            if(s.Area.Kind==ReadingAreaKind.Phone&&missing.Any(t=>t.Length>=160))batchSize=1;
            foreach(var pendingBatch in missing.Chunk(batchSize))
            {
                lifetime.Token.ThrowIfCancellationRequested();
                string[] batch;
                lock(gate){
                    if(disposed||!states.Contains(s)||s.Generation!=generation)return;
                    // Do not spend the provider on messages which were scrolled out while an earlier item ran.
                    var wanted=Pieces(s,s.Candidate,s.Panel).Select(Key).ToHashSet(StringComparer.Ordinal);
                    batch=pendingBatch.Where(t=>wanted.Contains(Key(t))).ToArray();
                }
                if(batch.Length==0)continue;
                IReadOnlyList<string> values;bool individual;
                lock(gate)individual=s.Area.Kind==ReadingAreaKind.Phone&&batch.Length==1&&batch[0].Length>=160;
                if(s.Area.Appearance?.ReviewedOnly==true)values=batch.Select(t=>reviewed?.Invoke(t)??"").ToArray();
                else {
                    try{if(individual){Trace?.Invoke(new(s.Area.Id,s.Area.Name,batch[0],"","sentence_item"));values=[await translator.TranslateAsync(batch[0],cancel.Token).ConfigureAwait(false)];}else values=await translator.TranslateManyAsync(batch,cancel.Token).ConfigureAwait(false);}
                    catch(TranslatorException error)when(error.Status==TranslatorStatus.OutputRejected){
                        if(batch.Length==1){lock(gate)RememberRejected(s,batch[0]);Trace?.Invoke(new(s.Area.Id,s.Area.Name,batch[0],RejectedOutput(batch[0]),"rejected_output",(int)Math.Clamp(now()-started,0,int.MaxValue),error.Status.ToString()));continue;}
                        // Some providers reject the whole batch for one damaged title. Recover the
                        // other cells individually; do not discard an otherwise readable map description.
                        var recovered=new string[batch.Length];
                        for(int i=0;i<batch.Length;i++){
                            try{recovered[i]=await translator.TranslateAsync(batch[i],cancel.Token).ConfigureAwait(false);}
                            catch(TranslatorException invalid)when(invalid.Status==TranslatorStatus.OutputRejected){recovered[i]="";}
                        }
                        values=recovered;
                    }
                }
                if(values.Count!=batch.Length)throw new TranslatorException(TranslatorStatus.EngineFailed);
                for(int i=0;i<batch.Length;i++){
                    var value=values[i];
                    if(!string.IsNullOrWhiteSpace(value)){lock(gate){var key=Key(batch[i]);if(s.Cache.Count>=128&&!s.Cache.ContainsKey(key)){
                        var visible=(s.Panel?.Cells.Select(c=>Key(c.Source))??[]).Concat(s.LastSourcePanel?.Cells.Select(c=>Key(c.Source))??[]).ToHashSet(StringComparer.Ordinal);
                        var stale=s.Cache.Keys.FirstOrDefault(k=>!visible.Contains(k));if(stale is not null)s.Cache.Remove(stale);
                    }s.Cache[key]=value;s.RejectedPieces.Remove(key);}}else lock(gate)RememberRejected(s,batch[i]);
                    Trace?.Invoke(new(s.Area.Id,s.Area.Name,batch[i],string.IsNullOrWhiteSpace(value)?RejectedOutput(batch[i]):value,string.IsNullOrWhiteSpace(value)?"rejected_output":"translated",(int)Math.Clamp(now()-started,0,int.MaxValue),string.IsNullOrWhiteSpace(value)?"OutputRejected":null));
                }
                PublishCached(s,generation,false,source);
            }
            PublishCached(s,generation,true,source);
        }
        catch(OperationCanceledException) { }
        catch(Exception error){if(!lifetime.IsCancellationRequested){var reason=error is TranslatorException failure?failure.Status.ToString()+(failure.DetailCode is {} detail?";detail="+detail:""):error.GetType().Name;lock(gate){if(s.Generation!=generation)return;s.TranslationError=reason;s.RetryAt=now()+1000;}Status?.Invoke(s.Area.Id,"تعذر طلب الترجمة: "+reason);Trace?.Invoke(new(s.Area.Id,s.Area.Name,source,"","failed",(int)Math.Clamp(now()-started,0,int.MaxValue),reason));Failed?.Invoke(s.Area.Id,reason);}}
        finally {
            bool restart=false;
            lock(gate){
                s.Busy=false;s.ActiveTranslation=null;
                if(!disposed&&states.Contains(s)&&s.Area.Kind is ReadingAreaKind.Notification or ReadingAreaKind.MapCard&&s.Generation!=generation&&s.Misses==0&&s.Candidate.Length>0&&now()-s.Seen<=650){s.Busy=true;restart=true;}
            }
            if(restart)_=Task.Run(()=>Translate(s));
        }
    }
    private static void RememberRejected(State s,string source){if(s.RejectedPieces.Count>=128)s.RejectedPieces.Remove(s.RejectedPieces.First());s.RejectedPieces.Add(Key(source));}
    internal static string VisibleCellTranslation(PanelCell cell,IReadOnlyDictionary<string,string> cache,PanelLayout? oldSource,PanelLayout? oldDisplay,bool phone)
    {
        if(cache.TryGetValue(Key(cell.Source),out var value)&&!string.IsNullOrWhiteSpace(value))return value;
        if(phone&&PhoneHeadingText(cell) is {} heading)return heading;
        if(!phone||oldSource is null||oldDisplay is null)return "";
        for(int i=0;i<Math.Min(oldSource.Cells.Count,oldDisplay.Cells.Count);i++){
            var prior=oldSource.Cells[i];
            if(Math.Abs(prior.Box.Top-cell.Box.Top)<.06&&PhonePanelTracker.Same(prior,cell)&&!string.IsNullOrWhiteSpace(oldDisplay.Cells[i].Text))return oldDisplay.Cells[i].Text;
        }
        return "";
    }
    private static string? PhoneHeadingText(PanelCell cell,bool allowUppercase=false)
    {
        if(!cell.Heading)return null;var source=cell.Source.Trim();
        if(ArabicGameNames.Speaker(source) is {} known)return known;
        // An unknown contact remains source-grounded metadata, never an invented Arabic name.
        // This exception does not apply to message bodies or untranslated interface headings.
        if(source.Length>60||!allowUppercase&&source.Where(char.IsLetter).All(char.IsUpper)||System.Text.RegularExpressions.Regex.IsMatch(source,@"\b(?:Suggested|Reminders|Notifications|Members|Messages|New)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return null;
        return System.Text.RegularExpressions.Regex.IsMatch(source,@"^[A-Z][A-Za-z'’.-]*(?: [A-Z][A-Za-z'’.-]*){0,2}$")?source:null;
    }
    private static AreaCaption Make(State s,string text,bool clear=false)=>new(s.Area.Id,Interlocked.Increment(ref captionRevision),text,s.Output??s.Area.PresentationOutput(),
        s.Area.FontSize,s.Area.Background,s.Area.Kind==ReadingAreaKind.Notification?Math.Max(s.Area.DurationMs,(s.Area.Appearance?.NotificationHoldMs??1200)+s.Area.IntervalMs*2):s.Area.DurationMs,clear,s.Area.Appearance);
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;}lifetime.Cancel();}
}

public sealed record AreaTrace(string AreaId,string AreaName,string Source,string Translation,string Stage,int ElapsedMs=0,string? Error=null);
