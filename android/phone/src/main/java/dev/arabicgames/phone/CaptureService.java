// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;
import android.content.*;
import android.content.pm.ServiceInfo;
import android.graphics.*;
import android.hardware.display.*;
import android.media.*;
import android.media.projection.*;
import android.os.*;
import android.util.DisplayMetrics;

import com.google.mlkit.vision.text.*;
import com.google.mlkit.vision.text.latin.TextRecognizerOptions;
import com.google.mlkit.nl.translate.*;
import com.google.mlkit.common.model.DownloadConditions;
import dev.arabicgames.Pairing;
import dev.arabicgames.ArabicPack;
import dev.arabicgames.SubtitleGate;
import java.nio.ByteBuffer;
import java.util.concurrent.atomic.AtomicBoolean;

public final class CaptureService extends Service {
 interface DialogueTransport{String translate(AiPreferences.Config config,String source,java.util.List<String> context)throws Exception;}
 private DialogueTransport dialogueTransport=AiClient::translateLive;
 private final DialogueContinuity dialogueContinuity=new DialogueContinuity();
 private volatile boolean recoverDialogue;private volatile float[] recoveredRegion;
 @Override public void onCreate(){super.onCreate();PipelineLog.bind(this);}
 static float[] dialogueBounds(){CaptureService s=current;if(s==null)return null;float[] tracked=s.recoveredRegion;return tracked!=null?tracked.clone():s.recoverDialogue?DialogueRegion.RECOVERY.clone():s.primaryRegion==null?ReadingCards.primary(s):s.primaryRegion.clone();}
 private long nextRecoveryProbe;
 static float[] dialogueBoundsForFrame(){
  CaptureService service=current;
  if(service==null)return null;
  return service.boundsForReading();
 }
 private synchronized float[] boundsForReading(){
  float[] tracked=recoveredRegion;
  if(tracked!=null)return tracked.clone();
  float[] primary=primaryRegion==null?ReadingCards.primary(this):primaryRegion.clone();
  if(GameNames.key(AiPreferences.game(this)).equals("gta6")&&getSharedPreferences("reading",0).getBoolean("dialogueRecovery",true))
   primary=DialogueRegion.paddedLiveBounds(primary);
  long now=SystemClock.elapsedRealtime();
  if(!recoverDialogue||now<nextRecoveryProbe)return primary;
  nextRecoveryProbe=now+1050;
  return DialogueRegion.RECOVERY.clone();
 }
 private boolean recoveryRegion(float[] region){return DialogueRegion.recovery(region)&&!java.util.Arrays.equals(region,primaryRegion);}
 private void resetDialogueRecovery(){recoverDialogue=false;recoveredRegion=null;nextRecoveryProbe=0;}
 private void noteEmptyDialogue(long now){if(now-lastText>=1500&&!DialogueProfile.rdr2(AiPreferences.game(this))&&getSharedPreferences("reading",0).getBoolean("dialogueRecovery",true)){recoverDialogue=true;recoveredRegion=null;}}

 static volatile CaptureService current;private static volatile boolean apiTestActive;
 static void suspendForApiTest(boolean active){apiTestActive=active;CaptureService s=current;if(active&&s!=null){s.epoch++;s.resetDialogueRecovery();s.localQueue.reset();s.gate.absent();}}
 private volatile boolean directActive;
 private volatile ArabicPack pack=ArabicPack.empty();
 static void refreshPack(){CaptureService s=current;if(s!=null)s.loadPack();}
 private void loadPack(){try{java.io.File f=new java.io.File(getFilesDir(),"arabic-pack.json");if(f.exists())pack=PackFiles.parse(new String(java.nio.file.Files.readAllBytes(f.toPath()),java.nio.charset.StandardCharsets.UTF_8));}catch(Exception e){pack=ArabicPack.empty();}}
 private final Handler ui=Build.VERSION.SDK_INT>=28?Handler.createAsync(Looper.getMainLooper()):new Handler(Looper.getMainLooper());
 private HandlerThread thread;private Handler frames;
 private String directSource="xbox";
 private MediaProjection projection;private VirtualDisplay display;private ImageReader reader;
 private TextRecognizer recognizer;private Translator translator;private RelayServer server;
 private PowerManager.WakeLock wake;
 private String archiveSession; // Accessed under the same monitor as publish().
 private final AtomicBoolean busy=new AtomicBoolean();
 private volatile boolean frameRepeatSafe;
 private int lastCropSignature,lastCropEpoch=-1;
 private long lastCropAt;
 private final DialogueWorkQueue localQueue=new DialogueWorkQueue();private volatile long lastLocalOcr;
 private boolean isLocal(){return engine!=null&&(AiPreferences.NATIVE.equals(engine.provider)||AiPreferences.LOCAL.equals(engine.provider));}
 private int localOcrInterval(){return isLocal()?LocalTiming.interval(this):ReadingOptions.captureMs(this);}
 private boolean localOcrAllowed(){return SystemClock.elapsedRealtime()-lastLocalOcr>=localOcrInterval();}
 private final SubtitleGate gate=new SubtitleGate();
 private volatile AiPreferences.Config engine;
 private volatile float[] primaryRegion;private ByteBuffer ps5DialoguePixels;private PhoneAreas areas;private final java.util.concurrent.ExecutorService areaWorker=java.util.concurrent.Executors.newFixedThreadPool(2);
 private final java.util.concurrent.ExecutorService tipWorker=java.util.concurrent.Executors.newSingleThreadExecutor();
 private volatile LocalModels.Session localSession;private int localLoadEpoch=-1,modelGeneration;
 private final java.util.ArrayDeque<String> history=new java.util.ArrayDeque<>();
 private final DialogueInferenceLane aiWorker=new DialogueInferenceLane();
 private volatile long cloudRetryAfter;private int cloudFailures;
 private volatile long lastPresentedAt,lastPresentedRead;
 private volatile int lastPresentedGeneration=-1;
 private final dev.arabicgames.SubtitleLease lease=new dev.arabicgames.SubtitleLease();
 private volatile boolean closed,ready;private boolean modelDownloading;private long sampled,lastText,started;
 private int width,height,density;private volatile int epoch;
 private final Runnable testLoop=new Runnable(){public void run(){
  if(closed||server==null)return;
  if(projection==null&&!directActive)server.subtitle("آرثر: لدينا 25 دولارًا — اختبار الحروف العربية فوق HDMI",4500);
  Status.clients=server.clients();ui.postDelayed(this,5000);
 }};
 @Override public int onStartCommand(Intent intent,int flags,int id){
  if(intent==null){stopSelf();return START_NOT_STICKY;}
  if("stop".equals(intent.getAction())){stopSelf();return START_NOT_STICKY;}
  try {
   current=this;
   foreground(projection!=null||"capture".equals(intent.getAction()));
   if(server==null){String code=getSharedPreferences("relay",MODE_PRIVATE).getString("pairingCode",null);if(code==null){code=Pairing.createCode();getSharedPreferences("relay",MODE_PRIVATE).edit().putString("pairingCode",code).apply();}server=new RelayServer(code,this);server.start(15000,false);Status.code=code;ui.post(testLoop);}
   if("test".equals(intent.getAction())){server.subtitle("آرثر: هذا اختبار العربية — 25 دولارًا",5000);Status.message="اختبار الربط فقط؛ لترجمة اللعبة اختر Xbox أو بدء ترجمة PS5. من الشاشة اختر اكتشاف الجوال ووافق على الرمز.";return START_NOT_STICKY;}
   if("ps5-preview".equals(intent.getAction())) {
    Status.clearSource("ps5");
    if(projection!=null){Status.message="أوقف مشاركة الشاشة قبل بدء PS5 المباشر.";return START_NOT_STICKY;}
    directSource="ps5";Status.running=true;Ps5Session.start(this);return START_NOT_STICKY;
   }
   if("ps5-pause".equals(intent.getAction())){pauseDirect(true);directActive=false;releaseWake();Status.source="";Status.message="توقفت الترجمة؛ فيديو PS5 مستمر.";return START_NOT_STICKY;}
   if("ps5".equals(intent.getAction())) {
    Status.clearSource("ps5");Status.clearEngine(null);
    if(projection!=null){Status.message="أوقف مشاركة الشاشة أولًا قبل تشغيل PS5 المباشر.";return START_NOT_STICKY;}
    dev.arabicgames.update.UpdateActivity.setPlaySessionActive(true);directSource="ps5";epoch++;finishArchive();resetDialogueRecovery();PipelineLog.event("dialogue","session_start","بدأت جلسة القراءة","");gate.absent();Status.framesRead=0;Status.observedOcr="";Status.source="";Status.arabic="";directActive=true;initEngine();Status.running=true;started=SystemClock.elapsedRealtime();lastText=started;
    if(wake==null){wake=((PowerManager)getSystemService(POWER_SERVICE)).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,"ArabicGames:PS5");wake.acquire(4*60*60*1000L);}Ps5Session.start(this);return START_NOT_STICKY;
   }
   if("direct".equals(intent.getAction())) {
    Status.clearSource("xbox");Status.clearEngine(null);
    Ps5Session.stop();if(projection==null)releaseWake();dev.arabicgames.update.UpdateActivity.setPlaySessionActive(true);directSource="xbox";
    if(projection!=null){Status.message="أوقف مشاركة الشاشة أولًا قبل فتح وضع Xbox المباشر.";return START_NOT_STICKY;}
    epoch++;finishArchive();resetDialogueRecovery();PipelineLog.event("dialogue","session_start","بدأت جلسة القراءة","");gate.absent();Status.framesRead=0;Status.observedOcr="";Status.source="";Status.arabic="";directActive=true;initEngine();Status.running=true;started=SystemClock.elapsedRealtime();lastText=started;return START_NOT_STICKY;
   }
   if(projection!=null)return START_NOT_STICKY;
   if(!"capture".equals(intent.getAction()))return START_NOT_STICKY;
   Status.clearSource("capture");Status.clearEngine(null);
   dev.arabicgames.update.UpdateActivity.setPlaySessionActive(true);directActive=false;Status.captureActive=true;
   Intent data=Build.VERSION.SDK_INT>=33?intent.getParcelableExtra("data",Intent.class):intent.getParcelableExtra("data");
   projection=((MediaProjectionManager)getSystemService(MEDIA_PROJECTION_SERVICE)).getMediaProjection(intent.getIntExtra("result",Activity.RESULT_CANCELED),data);
   if(projection==null)throw new IllegalStateException("Projection not granted");
   initEngine();
   projection.registerCallback(new MediaProjection.Callback(){
    @Override public void onStop(){stopSelf();}
    @Override public void onCapturedContentResize(int w,int h){if(frames!=null)frames.post(()->resize(w,h));}
   },ui);
   DisplayMetrics metrics=new DisplayMetrics();getSystemService(android.view.WindowManager.class).getDefaultDisplay().getRealMetrics(metrics);density=metrics.densityDpi;
   frames.post(()->resize(metrics.widthPixels,metrics.heightPixels));
   wake=((PowerManager)getSystemService(POWER_SERVICE)).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,"ArabicGames:Capture");wake.acquire(4 * 60 * 60 * 1000L);
   Status.running=true;started=SystemClock.elapsedRealtime();lastText=started;
  }catch(Exception e){if("capture".equals(intent.getAction()))Status.reportSource("capture","تعذر بدء مشاركة الشاشة. أعد منح إذن المشاركة.");Status.message="تعذر بدء الخدمة: "+e.getClass().getSimpleName()+". أعد فتح التطبيق وامنح إذن المشاركة مجددًا.";stopSelf();}
  return START_NOT_STICKY;
 }
 private void foreground(boolean capturing){
   NotificationManager manager=getSystemService(NotificationManager.class);
   manager.createNotificationChannel(new NotificationChannel("capture","قراءة ترجمة اللعبة",NotificationManager.IMPORTANCE_LOW));
   PendingIntent stop=PendingIntent.getService(this,2,new Intent(this,CaptureService.class).setAction("stop"),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
   PendingIntent open=PendingIntent.getActivity(this,1,new Intent(this,MainActivity.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
   Notification notification=new Notification.Builder(this,"capture").setSmallIcon(android.R.drawable.ic_menu_view).setContentTitle("مترجم الألعاب يعمل").setContentText("الربط نشط؛ اضغط إيقاف لإنهائه.").setContentIntent(open).setOngoing(true).addAction(new Notification.Action.Builder(null,"إيقاف",stop).build()).build();
   if(Build.VERSION.SDK_INT>=29)startForeground(1,notification,ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE | (capturing?ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION:0));else startForeground(1,notification);
 }
 private void resize(int fullWidth,int fullHeight){
  if(closed||projection==null||fullWidth<1||fullHeight<1)return;
  float scale=Math.min(1f,1280f/Math.max(fullWidth,fullHeight));int w=Math.max(2,(int)(fullWidth*scale));int h=Math.max(2,(int)(fullHeight*scale));
  if(w==width&&h==height)return;width=w;height=h;epoch++;resetDialogueRecovery();PipelineLog.event("dialogue","session_start","بدأت جلسة القراءة","");gate.absent();
  ImageReader next=ImageReader.newInstance(w,h,PixelFormat.RGBA_8888,2);
  try {
   if(display==null)display=projection.createVirtualDisplay("ArabicGameReader",w,h,density,DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,next.getSurface(),null,frames);
   else {display.resize(w,h,density);display.setSurface(next.getSurface());}
   ImageReader previous=reader;reader=next;reader.setOnImageAvailableListener(this::capture,frames);if(previous!=null)previous.close();
  }catch(Exception e){next.close();Status.message="تعذر إعداد صورة الشاشة؛ أوقف القراءة وأعد منح الإذن.";ui.post(this::stopSelf);}
 }
 private void capture(ImageReader from){
  Image image=null;Bitmap cropped=null;
  long now=SystemClock.elapsedRealtime();
  try {
   image=from.acquireLatestImage();if(image==null||closed||!ready||!localOcrAllowed()||now-sampled<(isLocal()?LocalTiming.interval(this):ReadingOptions.captureMs(this))||!busy.compareAndSet(false,true))return;
   sampled=now;int generation=epoch;
   Image.Plane p=image.getPlanes()[0];ByteBuffer buffer=p.getBuffer();int paddedWidth=p.getRowStride()/p.getPixelStride();
   Bitmap full=Bitmap.createBitmap(paddedWidth,image.getHeight(),Bitmap.Config.ARGB_8888);
   boolean dialogueOwnsFull=false;
   try{
    full.copyPixelsFromBuffer(buffer);
    float[] region=boundsForReading();int y=(int)(image.getHeight()*region[1]);int left=(int)(image.getWidth()*region[0]);
    cropped=Bitmap.createBitmap(full,left,y,Math.max(1,(int)(image.getWidth()*region[2])),Math.max(1,(int)(image.getHeight()*region[3])));
    // Submit dialogue first: area and dialogue recognition share one ML Kit lane.
    // A whole-frame dialogue crop retains the existing bitmap ownership path.
    if(cropped==full&&areas!=null)areas.offer(full);
    Bitmap bitmap=cropped;cropped=null;
    dialogueOwnsFull=bitmap==full;
    processBitmap(bitmap,now,generation,region);
    if(bitmap!=full)readAuxiliary(full,generation);
   }finally{if(!dialogueOwnsFull&&full!=cropped)full.recycle();}
  }catch(Exception e){if(cropped!=null)cropped.recycle();busy.set(false);Status.message="تعذر التقاط إطار. تحقق من أن البث ظاهر والجوال في الوضع الأفقي.";}
  finally{if(image!=null)image.close();}
 }
 private volatile boolean paddleDialogue;
 private void initEngine(){
  org.json.JSONObject primary=ReadingCards.dialogue(this);
  primaryRegion=ReadingCards.bounds(primary,"source");paddleDialogue=OcrReaders.paddle(primary);
  if(engine==null)loadTranslationSettings();
  if(thread==null){thread=new HandlerThread("latest-game-frame");thread.start();frames=new Handler(thread.getLooper());}
  if(recognizer!=null){ensureModel();return;}
  loadPack();
   recognizer=TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS);
   areaWorker.execute(()->DialogueStore.get(this));
   SharedDialogueMemory.start(this);
   areas=new PhoneAreas(this,this::translateArea,value->{Status.areaCaptions.put(value.optString("id"),value);if(server!=null)server.area(value);});
   areas.sessionMemory(this::knownArea,(source,arabic)->{
    if(getSharedPreferences("reading",0).getBoolean("history",true))
     DialogueStore.get(this).rememberArea(AiPreferences.game(this),source,arabic);
   },text->translateArea(text,tipWorker));
   areas.batch(this::translateAreaBatch,()->engine!=null&&AiPreferences.DEEPL.equals(engine.provider));
   translator=Translation.getClient(new TranslatorOptions.Builder().setSourceLanguage(TranslateLanguage.ENGLISH).setTargetLanguage(TranslateLanguage.ARABIC).build());
   ensureModel();
 }
 static boolean screenTest(){CaptureService s=current;if(s==null||s.closed||s.server==null)return false;String text="اختبار إرسال من الجوال إلى الشاشة — "+(SystemClock.elapsedRealtime()/1000%10000);Status.arabic=text;Status.message="أُرسل اختبار الربط؛ قراءة اللعبة إن كانت تعمل تستمر.";s.server.subtitle(text,10000);final int generation=s.epoch;s.ui.postDelayed(()->{if(!s.closed&&s.epoch==generation&&Status.arabic.equals(text)){Status.arabic="";s.server.clear();}},10000);return true;}
 static void retryModel(){CaptureService s=current;if(s!=null)s.ensureModel();}
 static void readingCardsChanged(){CaptureService s=current;if(s==null)return;org.json.JSONObject primary=ReadingCards.dialogue(s);float[] geometry=ReadingCards.bounds(primary,"source");boolean paddle=OcrReaders.paddle(primary);if(paddle!=s.paddleDialogue||!java.util.Arrays.equals(geometry,s.primaryRegion)){s.primaryRegion=geometry;s.paddleDialogue=paddle;readingChanged();}else if(s.areas!=null)s.areas.reload();}
 static void readingChanged(){CaptureService s=current;if(s==null)return;if(s.areas!=null)s.areas.reload();s.epoch++;s.resetDialogueRecovery();s.localQueue.reset();s.gate.resetMemory();s.lease.clear();synchronized(s.history){s.history.clear();}Status.arabic="";if(s.server!=null)s.server.clear();}
 static void translationChanged(){Status.clearEngine(null);CaptureService s=current;if(s==null||s.closed)return;
  s.epoch++;s.resetDialogueRecovery();s.localQueue.reset();if(s.localSession!=null){s.localSession.close();s.localSession=null;}s.modelDownloading=false;s.modelGeneration++;s.localLoadEpoch=-1;s.gate.resetMemory();s.lease.clear();synchronized(s.history){s.history.clear();}s.cloudRetryAfter=0;s.cloudFailures=0;s.ready=false;
  if(s.areas!=null)s.areas.reload();Status.arabic="";Status.cloudMetrics="آخر طلب AI: لم يكتمل طلب بالمحرك الجديد بعد.";if(s.server!=null)s.server.clear();s.loadTranslationSettings();s.ensureModel();
 }
 private void loadTranslationSettings(){try{engine=AiPreferences.read(this);}catch(Exception e){engine=new AiPreferences.Config(AiPreferences.provider(this),"","","",AiPreferences.cloud(this));Status.message="تعذر قراءة مفتاح AI. افتح إعدادات المحرك وأعد إدخاله.";}}
 static String directState(){CaptureService s=current;if(s==null||s.closed)return "خدمة الربط متوقفة";if(!s.directActive)return "اختر وضع Xbox المباشر";if(!s.ready)return s.modelDownloading?"تجهيز نموذج العربية…":"نموذج العربية غير جاهز داخل جلسة القراءة";return s.localQueue.working()?"المحرك يترجم — قراءة الحوار مستمرة":s.busy.get()?"معالجة إطار":"جاهز لقراءة الفيديو";}
 private void ensureModel(){
  if(AiPreferences.memoryOnly(this)){ready=true;Status.message="تعمل الترجمات المراجعة فقط.";return;}
  if(engine!=null&&AiPreferences.NATIVE.equals(engine.provider)){
   if(closed||ready||localLoadEpoch==modelGeneration)return;
   if(!LocalModels.installed(this,engine.model)){Status.message="نزّل حزمة "+engine.model+" من إدارة النماذج المحلية.";return;}
   final int loadingEpoch=modelGeneration;localLoadEpoch=loadingEpoch;modelDownloading=true;String model=engine.model;Status.message="تحميل "+model+" في ذاكرة الجوال…";
   aiWorker.execute(()->{try{LocalModels.Session loaded=new LocalModels.Session(this,model);ui.post(()->{if(closed||modelGeneration!=loadingEpoch){loaded.close();if(!closed){modelDownloading=false;localLoadEpoch=-1;ensureModel();}return;}localSession=loaded;modelDownloading=false;ready=true;Status.message=model+" جاهز محليًا على الجوال.";});}catch(Exception|LinkageError e){ui.post(()->{if(closed||modelGeneration!=loadingEpoch)return;modelDownloading=false;localLoadEpoch=-1;ready=false;Status.message="تعذر تحميل النموذج المحلي؛ افحص الحزمة ومحرك التشغيل من إدارة النماذج.";Status.reportEngine(AiPreferences.NATIVE,"تعذر تشغيل النموذج المحلي. راجع إدارة النماذج.");});}});return;
  }
  if(engine!=null&&engine.cloud()){ready=true;Status.message="محرك "+engine.label()+" جاهز للطلب؛ لم يُختبر الاتصال بعد.";return;}
  if(closed||translator==null||ready||modelDownloading)return;final int downloadingGeneration=modelGeneration;modelDownloading=true;Status.message="تجهيز نموذج العربية للجلسة…";
  translator.downloadModelIfNeeded(new DownloadConditions.Builder().requireWifi().build())
   .addOnSuccessListener(v->{if(closed||modelGeneration!=downloadingGeneration)return;modelDownloading=false;ready=true;Status.modelReady=true;Status.message="النموذج جاهز للجلسة. شغّل قراءة الفيديو بعد ظهور اللعبة.";})
   .addOnFailureListener(e->{if(closed||modelGeneration!=downloadingGeneration)return;modelDownloading=false;ready=false;Status.reportEngine(AiPreferences.LOCAL,"تعذر تجهيز العربية. افتح المترجم وافحص تنزيل النموذج.");Status.message="تعذر تجهيز النموذج للجلسة. افحص تنزيله من الصفحة الرئيسية ثم أعد فتح Xbox المباشر.";});
 }
 static void pauseDirect(){pauseDirect(false);}
 static void pauseDirect(boolean endSession){
  CaptureService s=current;
  if(s==null||!s.directActive)return;
  s.epoch++;s.resetDialogueRecovery();s.localQueue.reset();s.gate.absent();s.lease.clear();
  Status.arabic="";
  if(endSession){s.finishArchive();s.lastLocalOcr=0;}
  s.checkpointSession();
  if(s.areas!=null)s.areas.sourceUnavailable();
  if(s.server!=null)s.server.clear();
 }
 static void xboxVideoUnavailable(){
  CaptureService s=current;
  if(s!=null&&"xbox".equals(s.directSource)){s.lastLocalOcr=0;pauseDirect();}
 }
 private volatile long lastXboxArea;
 static boolean xboxAreaDue(long now,long previous,boolean warm){return now-previous>=(warm?650:310);}
 private boolean xboxAreaDue(long now){
  return xboxAreaDue(now,lastXboxArea,ReadingOptions.thermalStatus(this)>=PowerManager.THERMAL_STATUS_MODERATE);
 }
 static boolean needsAuxiliaryFrame(){
  CaptureService s=current;
  return s!=null&&s.areas!=null&&(s.areas.needsVisualFrame()||s.xboxAreaDue(SystemClock.elapsedRealtime())&&s.areas.needsFrame());
 }
 private void readXboxArea(Bitmap frame,long now){
  if(areas==null)return;
  areas.verifyFrame(frame);
  if(xboxAreaDue(now)&&areas.offer(frame,()->{}))lastXboxArea=now;
 }
 static boolean receivingFrames(){
  CaptureService service=current;
  return service!=null&&!service.closed&&service.lastLocalOcr>0&&SystemClock.elapsedRealtime()-service.lastLocalOcr<3000;
 }
 static boolean sessionReading(){
  CaptureService s=current;
  if(s==null||s.closed)return false;
  if(s.projection!=null)return true;
  if(!s.directActive)return false;
  Activity player=LiveTools.player();
  return player instanceof XboxActivity xbox?xbox.readingRequested():("ps5".equals(s.directSource)||receivingFrames());
 }
 static boolean engineReady(){CaptureService s=current;return s!=null&&!s.closed&&s.ready&&SystemClock.elapsedRealtime()>=s.cloudRetryAfter;}
 static boolean xboxSessionAvailable(){
  CaptureService service=current;
  return service!=null&&!service.closed&&service.directActive&&"xbox".equals(service.directSource);
 }
 // This is a scheduling hint only. The frame receiver still checks the real admission gate.
 static long xboxRetryMs(long now){
  CaptureService s=current;
  if(apiTestActive||s==null||s.closed||!s.directActive||!"xbox".equals(s.directSource)||!s.ready)return -1;
  return XboxFramePacing.admissionWait(now,s.lastLocalOcr,s.localOcrInterval(),s.busy.get());
 }
 static boolean acceptsDirect(){CaptureService s=current;return !apiTestActive&&s!=null&&!s.closed&&s.directActive&&!"ps5".equals(s.directSource)&&s.ready&&s.localOcrAllowed()&&!s.busy.get();}
 static void ps5Failed(){CaptureService s=current;if(s!=null&&"ps5".equals(s.directSource)){Status.reportSource("ps5","تعذر اتصال PlayStation. افتح المصدر وراجع الاقتران.");s.ui.post(s::stopSelf);}}
 static void ps5Rgba(java.nio.ByteBuffer buffer,int w,int h,int stride){
  CaptureService s=current;if(apiTestActive||s==null||s.closed||!s.directActive||!"ps5".equals(s.directSource)||!s.ready||!s.localOcrAllowed()||w<2||h<2||w>3840||h>2160||stride<w*4||stride%4!=0||((long)stride*h)>buffer.capacity()||!s.busy.compareAndSet(false,true))return;
  int generation=s.epoch;long now=SystemClock.elapsedRealtime();Bitmap full=null,crop=null;
  try{
   float[] region=s.boundsForReading();
   int x=Math.min(w-1,(int)(w*region[0])),y=Math.min(h-1,(int)(h*region[1]));
   int cw=Math.max(1,Math.min(w-x,(int)(w*region[2]))),ch=Math.max(1,Math.min(h-y,(int)(h*region[3])));
   java.nio.ByteBuffer pixels=buffer.duplicate();pixels.clear();
   if(s.areas!=null&&s.areas.needsFrame()){
    full=Bitmap.createBitmap(stride/4,h,Bitmap.Config.ARGB_8888);full.copyPixelsFromBuffer(pixels);
    crop=Bitmap.createBitmap(full,x,y,cw,ch);
    // If the reader owns the entire frame, let the auxiliary path take its crop
    // before handing that same object to dialogue. Normally dialogue is a subregion.
    if(crop==full){s.areas.offer(full);full=null;}
   }else{
    int bytes=cw*ch*4;
    if(s.ps5DialoguePixels==null||s.ps5DialoguePixels.capacity()<bytes)
     s.ps5DialoguePixels=ByteBuffer.allocate(bytes);
    ByteBuffer rows=s.ps5DialoguePixels;
    rows.clear();
    for(int row=0;row<ch;row++){int start=(y+row)*stride+x*4;pixels.limit(start+cw*4);pixels.position(start);rows.put(pixels);}
    rows.flip();crop=Bitmap.createBitmap(cw,ch,Bitmap.Config.ARGB_8888);crop.copyPixelsFromBuffer(rows);
   }
   Bitmap image=crop,auxiliary=full;
   if(s.frames.post(()->{
    try{
     if(s.closed||generation!=s.epoch){image.recycle();s.busy.set(false);return;}
     s.processBitmap(image,now,generation,region);
     if(auxiliary!=null)s.readAuxiliary(auxiliary,generation);
    }finally{if(auxiliary!=null)auxiliary.recycle();}
   })){
    crop=null;full=null;
   }else{
    image.recycle();if(auxiliary!=null)auxiliary.recycle();s.busy.set(false);
   }
  }catch(Exception e){if(crop!=null)crop.recycle();if(full!=null&&full!=crop)full.recycle();s.busy.set(false);Status.message="تعذرت قراءة إطار PS5.";}
 }
 static void directJpeg(byte[] jpeg){directJpeg(jpeg,false,0);}
 static void directJpeg(byte[] jpeg,boolean cropFull,int rotation){directJpeg(jpeg,cropFull,rotation,dialogueBounds());}
 static void directJpeg(byte[] jpeg,boolean cropFull,int rotation,float[] capturedRegion){
  directJpeg(jpeg,cropFull,rotation,capturedRegion,true);
 }
 static void directJpeg(byte[] jpeg,boolean cropFull,int rotation,float[] capturedRegion,boolean updatePreview){
  directJpeg(jpeg,cropFull,rotation,capturedRegion,updatePreview,0);
 }
 static void directJpeg(byte[] jpeg,boolean cropFull,int rotation,float[] capturedRegion,boolean updatePreview,long ageMs){
  CaptureService s=current;if(s==null||s.closed||!s.directActive||!s.ready||!s.localOcrAllowed()||!s.busy.compareAndSet(false,true))return;
  int generation=s.epoch;long now=SystemClock.elapsedRealtime()-Math.max(0,Math.min(650,ageMs));
  s.frames.post(()->{
   Bitmap full=null,crop=null;
   try{
    if(s.closed||generation!=s.epoch){s.busy.set(false);return;}
    full=BitmapFactory.decodeByteArray(jpeg,0,jpeg.length);if(full==null)throw new IllegalArgumentException("Bad frame");
    if(rotation!=0){Matrix m=new Matrix();m.postRotate(rotation);Bitmap rotated=Bitmap.createBitmap(full,0,0,full.getWidth(),full.getHeight(),m,true);if(rotated!=full)full.recycle();full=rotated;}
    if(cropFull&&updatePreview)PhoneVideoPreview.publishBitmap(full);
    float[] region=capturedRegion==null?ReadingCards.primary(s):capturedRegion;
    crop=cropFull?Bitmap.createBitmap(full,(int)(full.getWidth()*region[0]),(int)(full.getHeight()*region[1]),
        Math.max(1,(int)(full.getWidth()*region[2])),Math.max(1,(int)(full.getHeight()*region[3]))):full;
    Bitmap image=crop;crop=null;
    Bitmap areaFrame=cropFull&&full!=image?full:null;
    full=null;
    try{
     if(cropFull&&areaFrame==null)s.readXboxArea(image,SystemClock.elapsedRealtime());
     s.processBitmap(image,now,generation,region);
     if(areaFrame!=null)s.readXboxArea(areaFrame,SystemClock.elapsedRealtime());
    }finally{if(areaFrame!=null)areaFrame.recycle();}
   }catch(Exception|OutOfMemoryError e){if(crop!=null)crop.recycle();if(full!=null)full.recycle();s.busy.set(false);Status.message="تعذرت قراءة إطار Xbox؛ ستُعاد المحاولة مع الإطار التالي.";}
  });
 }
 private void readAuxiliary(Bitmap frame,int generation){
  PhoneAreas cards=areas;
  if(cards==null||closed||generation!=epoch)return;
  // Auxiliary failure must not release a dialogue frame still owned by OCR.
  try{cards.offer(frame);}catch(RuntimeException ignored){}
 }
 private void processBitmap(Bitmap bitmap,long now,int generation,float[] region){
   if(!ReadingOptions.translationEnabled(this)||apiTestActive||projection!=null&&Status.translatorUiVisible){bitmap.recycle();busy.set(false);return;}
   long at=SystemClock.elapsedRealtime();
   int signature=dialoguePixels(bitmap);
   if(frameRepeatSafe&&lastCropEpoch==generation&&lastCropSignature==signature&&at-lastCropAt<340){
    bitmap.recycle();busy.set(false);return;
   }
   frameRepeatSafe=false;lastCropEpoch=generation;lastCropSignature=signature;lastCropAt=at;
   lastLocalOcr=at;Status.framesRead++;PipelineMetrics.ocr.incrementAndGet();
   try{
    OcrReaders.read(this,"dialogue",paddleDialogue,recognizer,bitmap)
     .addOnSuccessListener(command->{Handler handler=frames;if(handler==null||!handler.post(command))command.run();},result->{
      int bitmapWidth=bitmap.getWidth(),bitmapHeight=bitmap.getHeight();
      bitmap.recycle();
      if(closed||generation!=epoch){busy.set(false);return;}
      try{
       DialogueRegion.Selection selection=selectDialogue(result,bitmapWidth,bitmapHeight,region);
       processRecognized(result.getText(),selection,bitmapWidth,bitmapHeight,region,now,generation);
      }catch(RuntimeException error){frameReadFailed(generation);}
     }).addOnFailureListener(Runnable::run,error->{bitmap.recycle();frameReadFailed(generation);});
   }catch(RuntimeException error){
    bitmap.recycle();
    frameReadFailed(generation);
   }
 }
 private void frameReadFailed(int generation){
  busy.set(false);
  if(closed||generation!=epoch)return;
  PipelineMetrics.ocrFailures.incrementAndGet();
  Status.message="تعذرت قراءة الإطار؛ ستُستأنف القراءة مع الإطار التالي.";
  CardDiagnostics.state("dialogue",Status.message);
  PipelineLog.event("dialogue","ocr_failure",Status.message,"");
 }
 private static int dialoguePixels(Bitmap bitmap){
  int width=bitmap.getWidth(),height=bitmap.getHeight(),hash=31*width+height;
  for(int y=0;y<18;y++)for(int x=0;x<40;x++){
   int color=bitmap.getPixel((2*x+1)*width/80,(2*y+1)*height/36);
   hash=31*hash+(color&0x00f8f8f8);
  }
  return hash;
 }
 void processRecognized(String raw,DialogueRegion.Selection selection,int bitmapWidth,int bitmapHeight,float[] region,long now,int generation){
     if(closed||generation!=epoch){busy.set(false);return;}
     CardDiagnostics.read("dialogue",selection.rawLines);long readDone=SystemClock.elapsedRealtime();String observed=ReadingRegion.sourceLimit(SubtitleGate.normalize(selection.text));Status.observedOcr=observed;Status.rawOcr=ReadingRegion.sourceLimit(raw);
     try{org.json.JSONObject details=new org.json.JSONObject().put("raw_lines",selection.rawLines).put("selected_lines",selection.accepted).put("reason",selection.reason).put("accepted_text",observed).put("width",bitmapWidth).put("height",bitmapHeight).put("recovery",recoveryRegion(region)).put("capture_region",new org.json.JSONArray(region)).put("stored_region",new org.json.JSONArray(primaryRegion==null?region:primaryRegion)).put("read_ms",readDone-now);PipelineLog.event("dialogue","ocr_selection",observed.isEmpty()?"قُرئ نص ولم يُقبل كحوار: "+DialogueRegion.reason(selection.reason):"قُبل الحوار من الصورة",raw,"",details);}catch(org.json.JSONException ignored){}
     String cleaned=getSharedPreferences("reading",0).getBoolean("dialogueOnly",true)?CaptionNoise.clean(this,observed,AiPreferences.game(this)):observed;
     String text=dialogueContinuity.filter(DialogueContinuity.uniqueLines(DialogueProfile.english(cleaned,AiPreferences.game(this))),readDone,generation);
     if(!text.isEmpty()&&recoveryRegion(region)){float[] located=DialogueRegion.tracked(selection,bitmapWidth,bitmapHeight,region);if(located!=null){recoveredRegion=located;recoverDialogue=false;PipelineLog.event("dialogue","region_recovered","استُعيد موضع الحوار تلقائيًا لهذه الجلسة",text);}}
     if(text.isEmpty()){frameRepeatSafe=true;noteEmptyDialogue(readDone);CardDiagnostics.state("dialogue",selection.rawLines==0?"لم يقرأ نصًا؛ تُفحص منطقة الحوار":"لم يُقبل الحوار: "+DialogueRegion.reason(selection.reason));if(!observed.isEmpty()&&cleaned.isEmpty())PipelineLog.event("dialogue","filtered_ui","استُبعد النص بمرشح القوائم",observed);PipelineMetrics.empty.incrementAndGet();if(!observed.isEmpty()&&cleaned.isEmpty())PipelineMetrics.filtered.incrementAndGet();
      if(readDone-lastText>ReadingOptions.goneMs(this)&&readDone-lastPresentedAt>=700){gate.absent();lease.clear();if(!Status.arabic.isEmpty()){Status.arabic="";if(server!=null)server.clear();}}
      if(!observed.isEmpty()&&cleaned.isEmpty())Status.message="تم تجاهل قوائم Xbox أو أسماء الطاقم. خيار الحوار فقط من قائمة الجلسة.";else if(readDone-started>10000&&readDone-lastText>10000)Status.message="لم يظهر نص: فعّل ترجمة اللعبة الإنجليزية. قد يكون البث أسود أو محميًا من الالتقاط؛ لا يمكن قراءة محتوى محمي.";
      busy.set(false);return;
     }
     lastText=readDone;
     if(!recoveryRegion(region))recoverDialogue=false;
     if(gate.alreadyShown(text)){frameRepeatSafe=true;CardDiagnostics.state("dialogue","الحوار نفسه معروض؛ لا نكرر طلب المحرك");if(lease.renew(text,readDone)){Status.arabic=lease.text();if(server!=null)server.subtitle(lease.text(),5000);}busy.set(false);return;}
     String reviewed=reviewedArea(text);
     if(reviewed!=null){Status.source=text;publishReady(text,reviewed,now,readDone,generation,"ترجمة محفوظة — دون طلب محرك");return;}
     if(AiPreferences.memoryOnly(this)){
      CardDiagnostics.state("dialogue","لا توجد ترجمة مراجعة لهذا السطر");
      busy.set(false);return;
     }
     if(AiPreferences.preferSaved(this)){
      String remembered=DialogueStore.get(this).remembered(AiPreferences.game(this),text);
      if(remembered!=null){Status.source=text;publishReady(text,remembered,now,readDone,generation,"ذاكرة الجهاز");return;}
     }
     String known=gate.cached(text);
     if(known!=null){publishReady(text,known,now,readDone,generation,"ذاكرة الترجمة");return;}
     if(AiPreferences.preferSaved(this)&&text.indexOf('\n')>=0){
      String game=AiPreferences.game(this);
      String composed=SavedDialogueLines.resolve(text,line->{
       String corrected=reviewedArea(line);
       return corrected!=null?corrected:DialogueStore.get(this).remembered(game,line);
      });
      if(composed!=null){publishReady(text,composed,now,readDone,generation,"ذاكرة الجهاز — سطور محفوظة");return;}
     }
     int settle=isLocal()?LocalTiming.settle(this):ReadingOptions.settleMs(this);
     if(!gate.accept(text,now,DialogueRegion.liveSettle(selection,text,settle,bitmapWidth,bitmapHeight,region))){CardDiagnostics.state("dialogue","بانتظار استقرار الحوار");PipelineLog.event("dialogue","settling","بانتظار ثبات النص قبل إرساله",text);busy.set(false);return;}
     retirePreviousDialogue(readDone,generation);
     Status.source=text;
     CardDiagnostics.state("dialogue","جارٍ الترجمة");
     if(engine!=null&&(engine.cloud()||AiPreferences.NATIVE.equals(engine.provider)||AiPreferences.LOCAL.equals(engine.provider))){
      if(readDone>=cloudRetryAfter){if(localQueue.offer(text,generation,now,readDone)){PipelineMetrics.queued.incrementAndGet();PipelineLog.event("dialogue","queued","الحوار في قائمة الترجمة",text);}}else{CardDiagnostics.state("dialogue","بانتظار مهلة إعادة محاولة المحرك");PipelineLog.event("dialogue","retry_wait","مهلة الخدمة بعد فشل طلب سابق",text);}busy.set(false);drainLocalQueue();return;
     }
     translator.translate(text).addOnSuccessListener(arabic->{if(!closed&&generation==epoch)Status.clearEngine(AiPreferences.LOCAL);publish(text,arabic,now,readDone,SystemClock.elapsedRealtime(),generation,"النموذج المحلي");})
      .addOnFailureListener(e->{PipelineMetrics.failures.incrementAndGet();gate.retry();if(!closed&&generation==epoch)Status.reportEngine(AiPreferences.LOCAL,"تعذرت الترجمة المحلية. افتح المترجم للتحقق من النموذج.");Status.message="تعذرت ترجمة هذا السطر محليًا؛ ستُعاد المحاولة.";busy.set(false);});
 }
 private synchronized void retirePreviousDialogue(long readDone,int generation){
  if(Status.arabic.isEmpty()||!presentationInOrder(generation,readDone))return;
  lastPresentedGeneration=generation;
  lastPresentedRead=readDone;
  gate.absent();
  lease.clear();
  Status.arabic="";
  if(server!=null)server.clear();
 }
 private void publishReady(String source,String arabic,long captured,long readDone,int generation,String origin){Status.source=source;publish(source,arabic,captured,readDone,readDone,generation,origin);}
 private void drainLocalQueue(){
  if(closed)return;DialogueWorkQueue.Job job=localQueue.takeForLive(SystemClock.elapsedRealtime());if(job==null)return;LocalModels.Session local=localSession;AiPreferences.Config selected=engine;java.util.List<String> context;synchronized(history){context=new java.util.ArrayList<>(history);}
  aiWorker.execute(()->{try{boolean nativeModel=AiPreferences.NATIVE.equals(selected.provider);if(job.ready==null&&nativeModel&&local==null||closed||job.generation!=epoch)return;long sent=SystemClock.elapsedRealtime();
   // A reserved job can wait behind native area inference (same worker). Do
   // not spend another inference on a subtitle already too old to display.
   if(!localQueue.canStartLive(job,sent,selected.cloud()?6500:LocalTiming.maxAge(this))){
    PipelineMetrics.expired.incrementAndGet();
    PipelineLog.event("dialogue","expired_before_inference","انتهى عمر السطر قبل بدء الاستدلال؛ أُتيح الدور للسطر التالي",job.source);
    return;
   }
   PipelineLog.event("dialogue","request","أُرسل الحوار إلى المحرك",job.source);String arabic=job.ready!=null?job.ready:nativeModel?local.translate(job.source):selected.cloud()?dialogueTransport.translate(selected,job.source,context):com.google.android.gms.tasks.Tasks.await(translator.translate(job.source),8,java.util.concurrent.TimeUnit.SECONDS);long finished=SystemClock.elapsedRealtime();ui.post(()->{
    if(!closed&&job.generation==epoch){
     gate.remember(job.source,arabic);cloudFailures=0;
     Status.cloudMetrics=selected.label()+": "+selected.model+" | استدلال: "+(finished-sent)+" ms | انتظار: "+(sent-job.readDone)+" ms";
     try{
      if(localQueue.current(job)&&presentationInOrder(job.generation,job.readDone)){
       Status.clearEngine(selected.provider);
       long maxAge=selected.cloud()?6500:LocalTiming.maxAge(this);
       if(SystemClock.elapsedRealtime()-job.captured<=maxAge)
        publish(job.source,arabic,job.captured,job.readDone,finished,job.generation,job.origin==null?selected.label():job.origin,false,finished-sent,sent-job.readDone);
       else{PipelineMetrics.expired.incrementAndGet();PipelineLog.event("dialogue","expired","عادت الترجمة بعد انتهاء عمر السطر",job.source,arabic,null);CardDiagnostics.state("dialogue","عادت ترجمة متأخرة؛ حُفظت في الذاكرة");Status.message=selected.cloud()?"تأخرت خدمة الترجمة لهذا السطر؛ حُفظت النتيجة دون عرض حوار قديم.":"النموذج المحلي بطيء لهذا السطر؛ حُفظ دون عرض نص قديم. اضبط أقصى عمر للسطر من سرعة القراءة المحلية.";}
      }else{PipelineMetrics.superseded.incrementAndGet();PipelineLog.event("dialogue","cancelled","تغيّرت جلسة القراءة قبل اكتمال الطلب",job.source);}
     }finally{
      // Never put optional contribution or memoization work ahead of sending the live line.
      if(AiPreferences.DEEPL.equals(selected.provider))SharedDialogueMemory.offer(this,GameNames.key(selected.game),job.source,arabic);
      if(getSharedPreferences("reading",0).getBoolean("history",true))DialogueStore.get(this).rememberArea(selected.game,job.source,arabic);
     }
    }
   });
  }catch(Exception e){PipelineMetrics.failures.incrementAndGet();PipelineLog.event("dialogue","request_failed","فشل طلب المحرك",job.source,"",PipelineLog.failure(e));ui.post(()->{if(!closed&&job.generation==epoch&&localQueue.current(job)){Status.reportEngine(selected.provider,"لم ينجح طلب الترجمة. راجع المترجم للاختبار والتفاصيل.");gate.retry();long delay=1000;if(e instanceof AiClient.Failure){AiClient.Failure failure=(AiClient.Failure)e;delay=failure.status==0?0:AiClient.retryDelay(failure,cloudFailures++);Status.message=failure.getMessage();}else Status.message="تعذرت ترجمة السطر محليًا؛ ستُعاد المحاولة دون تراكم طلبات.";cloudRetryAfter=SystemClock.elapsedRealtime()+delay;CardDiagnostics.state("dialogue",Status.message);}});}finally{ui.post(()->{localQueue.finish(job);drainLocalQueue();});}});
 }
 private DialogueRegion.Selection selectDialogue(com.google.mlkit.vision.text.Text result,int width,int height,float[] region){
  String game=AiPreferences.game(this);
  if(!DialogueProfile.rdr2(game)){
   boolean recovery=recoveryRegion(region);
   DialogueRegion.Selection selected=selectDialogueRegion(result,width,height,region,recovery);
   if(recovery&&"recovery_requires_speaker".equals(selected.reason)&&GameNames.key(game).equals("gta6")){
    DialogueRegion.Selection lower=selectDialogueRegion(result,width,height,region,false);
    if(DialogueRegion.knownRecoveryCandidate(lower,width,height,region)
        &&knownArea(DialogueProfile.english(lower.text,game))!=null)return lower;
   }
   return selected;
  }
  java.util.List<DialogueRegion.Line> lines=DialogueRegion.lines(result);StringBuilder text=new StringBuilder();for(DialogueRegion.Line line:lines){Rect box=line.box;float center=box==null?0:region[0]+region[2]*box.exactCenterX()/Math.max(1,width);if(DialogueProfile.interactionPrompt(line.text,center))continue;if(text.length()>0)text.append('\n');text.append(line.text);}return new DialogueRegion.Selection(text.toString(),text.length()==0?"empty_ocr":"selected",lines.size(),lines.size(),null,false);
 }
 private DialogueRegion.Selection selectDialogueRegion(com.google.mlkit.vision.text.Text result,int width,int height,float[] region,boolean recovery){
  return areas==null?DialogueRegion.select(result,width,height,region,recovery,(text,box)->false):areas.selectDialogue(result,width,height,region,recovery);
 }
 private java.util.concurrent.CompletableFuture<java.util.List<String>> translateAreaBatch(java.util.List<String> texts){
  var result=new java.util.concurrent.CompletableFuture<java.util.List<String>>();AiPreferences.Config selected=engine;
  if(closed||!ready||selected==null||!AiPreferences.DEEPL.equals(selected.provider)){result.completeExceptionally(new IllegalStateException("Engine not ready"));return result;}
  areaWorker.execute(()->{try{if(result.isCancelled())return;if(closed)throw new IllegalStateException("Closed");var translated=new java.util.ArrayList<String>();var missing=new java.util.ArrayList<String>();var indexes=new java.util.ArrayList<Integer>();for(int i=0;i<texts.size();i++){String known=knownArea(texts.get(i));translated.add(known==null?"":known);if(known==null){missing.add(texts.get(i));indexes.add(i);}}if(!missing.isEmpty()&&!AiPreferences.memoryOnly(this)){var values=AiClient.sendManyIndependent(selected,missing,AiClient.endpoint(selected));for(int i=0;i<values.size();i++)if(!values.get(i).isEmpty())translated.set(indexes.get(i),CaptionPolicy.repetition(missing.get(i),CaptionPolicy.localize(missing.get(i),FormalArabic.normalize(values.get(i)))));}result.complete(translated);}catch(Exception error){result.completeExceptionally(error);}});return result;
 }
 private String reviewedArea(String text){String known=DialogueStore.get(this).reviewed(AiPreferences.game(this),text);if(known==null)known=FormalArabic.ready(text);if(known==null)known=CommunityCorrections.find(this,AiPreferences.game(this),text);
  if(known==null&&GameNames.same(pack.game,AiPreferences.game(this))){
   String packed=pack.find(text);
   if(packed!=null&&!FormalArabic.needsRephrase(text,packed))known=packed;
  }
  return known;}
 private String knownArea(String text){
  String reviewed=reviewedArea(text);
  if(reviewed!=null||AiPreferences.memoryOnly(this)||!AiPreferences.preferSaved(this))return reviewed;
  return DialogueStore.get(this).remembered(AiPreferences.game(this),text);
 }
 private java.util.concurrent.CompletableFuture<String> translateArea(String text){return translateArea(text,areaWorker);}
 private java.util.concurrent.CompletableFuture<String> translateArea(String text,java.util.concurrent.ExecutorService cloudWorker){
  java.util.concurrent.CompletableFuture<String> result=new java.util.concurrent.CompletableFuture<>();
  String known=knownArea(text);if(known!=null||AiPreferences.memoryOnly(this)){result.complete(known==null?"":known);return result;}
  AiPreferences.Config selected=engine;if(closed||!ready||selected==null){result.completeExceptionally(new IllegalStateException("Engine not ready"));return result;}
  if(!selected.cloud()&&!AiPreferences.NATIVE.equals(selected.provider)){
   translator.translate(text).addOnSuccessListener(result::complete).addOnFailureListener(result::completeExceptionally);return result;
  }
  Runnable infer=()->{if(result.isCancelled())return;if(closed){result.completeExceptionally(new IllegalStateException("Closed"));return;}try{LocalModels.Session local=localSession;String arabic=AiPreferences.NATIVE.equals(selected.provider)?(local==null?"":local.translate(text)):translateIndependentArea(selected,text);if(arabic.trim().isEmpty())throw new java.io.IOException("Empty translation");result.complete(CaptionPolicy.repetition(text,CaptionPolicy.localize(text,FormalArabic.normalize(arabic)))); }catch(Exception error){result.completeExceptionally(error);}};
  if(selected.cloud())cloudWorker.execute(infer);else aiWorker.executeArea(infer);
  return result;
 }
 private String translateIndependentArea(AiPreferences.Config config,String text)throws AiClient.Failure{
  if(!AiPreferences.DEEPL.equals(config.provider)||text.length()<160)return AiClient.translateIndependent(config,text);
  java.util.List<String> chunks=MessageChunks.split(text);java.util.List<String> result=new java.util.ArrayList<>();for(int i=0;i<chunks.size();i+=4){var group=chunks.subList(i,Math.min(chunks.size(),i+4));var values=AiClient.sendManyIndependent(config,group,AiClient.endpoint(config));if(values.size()!=group.size()||values.stream().anyMatch(String::isEmpty))throw new AiClient.Failure("لم تكتمل ترجمة الفقاعة الطويلة؛ ستُعاد المحاولة");result.addAll(values);}return String.join(" ",result);
 }
 private boolean presentationInOrder(int generation,long readDone){return generation!=lastPresentedGeneration||readDone>=lastPresentedRead;}
 private void publish(String text,String arabic,long captured,long readDone,long translated,int generation,String origin){publish(text,arabic,captured,readDone,translated,generation,origin,true);}
 private void publish(String text,String arabic,long captured,long readDone,long translated,int generation,String origin,boolean releaseFrame){publish(text,arabic,captured,readDone,translated,generation,origin,releaseFrame,-1,0);}
 private synchronized void publish(String text,String arabic,long captured,long readDone,long translated,int generation,String origin,boolean releaseFrame,long inferenceMs,long queueMs){
  if(!origin.startsWith("تصحيحك المعتمد"))arabic=CommunityCorrections.improve(this,AiPreferences.game(this),text,DialogueProfile.arabic(text,arabic,AiPreferences.game(this)));
  arabic=CaptionPolicy.repetition(text,CaptionPolicy.localize(text,FormalArabic.normalize(arabic)));
  try{
   if(closed||generation!=epoch||gate.alreadyShown(text)||!presentationInOrder(generation,readDone)||areas!=null&&areas.blocksDialogue()&&!PhoneAreas.dialogue(text))return;
   arabic=DialogueContinuity.uniqueLines(arabic);
   String display=arabic;
   lastPresentedAt=SystemClock.elapsedRealtime();lastPresentedGeneration=generation;lastPresentedRead=readDone;
   CardDiagnostics.state("dialogue","تُعرض الترجمة");PipelineMetrics.published.incrementAndGet();
   gate.remember(text,arabic);gate.shown(text);lease.store(text,display,translated);Status.arabic=display;
   long relayStarted=SystemClock.elapsedRealtime();
   if(server!=null){server.subtitle(display,5000);Status.clients=server.clients();}
   long handedOff=SystemClock.elapsedRealtime(),totalMs=Math.max(0,handedOff-captured);
   try{PipelineLog.event("dialogue","displayed","أُرسلت الترجمة للمعاينة والشاشة",text,arabic,new org.json.JSONObject()
      .put("read_ms",readDone-captured).put("queue_ms",queueMs).put("inference_ms",inferenceMs)
      .put("publish_wait_ms",Math.max(0,relayStarted-translated)).put("relay_ms",handedOff-relayStarted)
      .put("total_ms",totalMs));}catch(org.json.JSONException ignored){}
   android.content.SharedPreferences writing=getSharedPreferences("reading",0);
   if(writing.getBoolean("history",true)){
    boolean archive=writing.getBoolean("archiveDialogueSessions",false);
    if(archive&&archiveSession==null)archiveSession=DialogueSessionArchive.sessionName();
    DialogueStore.get(this).add(engine==null?"":engine.game,writing.getString("region","subtitles"),text,arabic,origin,readDone-captured,translated-readDone,totalMs,inferenceMs,queueMs,archive?archiveSession:null);
   }
   String context=text+" → "+arabic;synchronized(history){if(history.isEmpty()||!history.peekLast().equals(context)){history.addLast(context);while(history.size()>3)history.removeFirst();}}
   Status.metrics="المصدر: "+origin+" | قراءة: "+(readDone-captured)+" ms | ترجمة: "+(translated-readDone)+" ms | تجهيز السطر: "+totalMs+" ms (حتى الإرسال من الجوال، دون زمن البث أو العرض على الشاشة)";
   Status.message="ترجمة نشطة — "+origin;

  }finally{if(releaseFrame)busy.set(false);}
 }
 private synchronized void finishArchive(){archiveSession=null;}
 private void checkpointSession(){
  if(getSharedPreferences("reading",0).getBoolean("history",true))DialogueStore.checkpointLoaded();
  PipelineLog.checkpoint();
 }
 private void releaseWake(){if(wake!=null){if(wake.isHeld())wake.release();wake=null;}}
 @Override public void onDestroy(){dev.arabicgames.update.UpdateActivity.setPlaySessionActive(false);Ps5Session.stop();directActive=false;closed=true;finishArchive();if(areas!=null)areas.close();checkpointSession();areaWorker.shutdownNow();tipWorker.shutdownNow();Status.source="";Status.arabic="";localQueue.reset();epoch++;ready=false;Status.running=false;Status.captureActive=false;Status.clients=0;Status.code="";ui.removeCallbacks(testLoop);
  if(server!=null){server.clear();server.stop();server=null;}current=null;
  if(display!=null)display.release();if(reader!=null)reader.close();if(projection!=null)projection.stop();
  if(localSession!=null){localSession.close();localSession=null;}aiWorker.shutdownNow();if(thread!=null)thread.quitSafely();if(recognizer!=null)recognizer.close();if(translator!=null)translator.close();
  releaseWake();stopForeground(true);super.onDestroy();
 }
 @Override public IBinder onBind(Intent intent){return null;}
}
