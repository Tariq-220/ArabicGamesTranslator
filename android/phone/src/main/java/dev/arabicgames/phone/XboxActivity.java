// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;
import android.content.*;
import android.graphics.Color;
import android.net.Uri;
import android.os.*;
import android.util.Base64;
import android.view.*;
import android.webkit.*;
import android.widget.*;
import org.json.*;
import java.nio.charset.StandardCharsets;
import java.io.*;

/** The official Xbox page stays intact; translation and local audio controls are separate. */
public final class XboxActivity extends Activity {
 static final String EDIT_CARDS="edit-cards-in-player";
 private AreaCaptionLayer areaLayer;private final java.util.Map<String,Long> areaRevisions=new java.util.HashMap<>();
 private SessionDashboard dashboard;private FrameLayout videoHost;private ReadingCardPanel cardEditor;private int originalOrientation;private double streamAspect;private XboxWebView browser;private XboxViewport viewport;private long lastRendererRestart=-60_000;private FrameLayout sessionContent;private TextView status,caption;private Button startButton,stopButton,soundButton;
 private ProximityDisplay proximity;
 private Button proximityButton;
 private View darkCover;private float previousBrightness;private int previousSystemUi;
 private String script,audioScript;private boolean phoneMuted=true;
 private final dev.arabicgames.ReadingSession reading=new dev.arabicgames.ReadingSession();
 private boolean pending,resumed,destroyed,toolsOpen;private int requestId;private long audioAt,pendingAt,nextUiRefresh,videoMissingAt;
 private boolean lockEligible;
 private long lastVideoHeartbeat=-1;
 boolean hasRecentVideo(){return lastVideoHeartbeat>=0&&SystemClock.elapsedRealtime()-lastVideoHeartbeat<3500;}
 boolean readingRequested(){return reading.requested();}
 private void videoSeen(){
  lastVideoHeartbeat=SystemClock.elapsedRealtime();
  if(Status.sourceProblem()!=null)Status.clearSource("xbox");
 }

 private long wakeRecoveryUntil,lastXboxProbe,nextFrameAt,lockTransitionUntil;
 private boolean drainingFrame,pollLocked;
 private static final String XBOX_REMOTE_PLAY="https://www.xbox.com/remoteplay";
 private Button retryXbox;
 private final Handler ui=Build.VERSION.SDK_INT>=28?Handler.createAsync(Looper.getMainLooper()):new Handler(Looper.getMainLooper());
 private final BroadcastReceiver screenPower=new BroadcastReceiver(){
  @Override public void onReceive(Context context,Intent intent){
   if(lockedSession()){
    wakeRecoveryUntil=SystemClock.elapsedRealtime()+5000;
    requestId++;pending=false;drainingFrame=false;nextFrameAt=0;
    ui.removeCallbacks(backgroundPause);
    pauseForBackground();
   }else if(!resumed&&!toolsOpen){
    ui.removeCallbacks(backgroundPause);
    ui.postDelayed(backgroundPause,600);
   }
  }
 };
 private final Runnable backgroundPause=this::pauseForBackground;
 private android.os.PowerManager.WakeLock lockedWake;
 private boolean keepAtLock(){return ReadingOptions.keepXboxAtLock(this);}
 private boolean lockedSession(){
  return !destroyed&&lockEligible&&reading.requested()&&keepAtLock()
    &&ReadingOptions.translationEnabled(this)&&CaptureService.xboxSessionAvailable()
    &&(proximity!=null&&proximity.covered()||lockSurface(
        getSystemService(PowerManager.class).isInteractive(),
        getSystemService(android.app.KeyguardManager.class).isKeyguardLocked()));
 }
 static boolean lockSurface(boolean interactive,boolean keyguard){return !interactive||keyguard;
 }
 private boolean keepRendererVisible(){
  return lockedSession()||!destroyed&&reading.requested()&&(
      toolsOpen&&Status.translatorUiVisible||lockEligible&&keepAtLock()&&SystemClock.elapsedRealtime()<lockTransitionUntil);
 }
 private final Runnable poll=new Runnable(){public void run(){
  if(destroyed||browser==null)return;
  boolean locked=lockedSession();
  if(!resumed&&!locked&&!(toolsOpen&&Status.translatorUiVisible)){
   if(lockedWake!=null)pauseForBackground();
   if(toolsOpen)ui.postDelayed(this,300);
   return;
  }
  // An awake encode may finish late (or never) after lock. Invalidate it even
  // if the power broadcast arrives after this poll, and also refresh on wake.
  if(locked!=pollLocked){
   pollLocked=locked;requestId++;pending=false;drainingFrame=false;nextFrameAt=0;
   try{
    PowerManager power=getSystemService(PowerManager.class);
    PipelineLog.event("dialogue","xbox_screen_state",locked?"التقاط Xbox في وضع القفل":"التقاط Xbox في الوضع العادي","","",new JSONObject()
      .put("locked_capture",locked).put("screen_interactive",power!=null&&power.isInteractive()));
   }catch(org.json.JSONException ignored){}
  }
  long now=SystemClock.elapsedRealtime();
  if(pending&&now-pendingAt>=1200){pending=false;drainingFrame=false;requestId++;PipelineMetrics.captureTimeouts.incrementAndGet();Status.message="تأخرت قراءة فيديو Xbox؛ أُعيد طلب إطار حديث.";}
  if(!locked&&Status.translatorUiVisible&&now>=nextUiRefresh){
   nextUiRefresh=now+125;
   String connection=Status.clients>0?"شاشات متصلة: "+Status.clients:"لا توجد شاشة متصلة";
  String summary=connection+" · "+(reading.requested()?CaptureService.directState():"اضغط بدء الترجمة")+"\n"+Status.message;
  if(!android.text.TextUtils.equals(status.getText(),summary))status.setText(summary);
  for(org.json.JSONObject area:Status.areaCaptions.values()){String id=area.optString("id");long revision=area.optLong("revision");if(areaRevisions.getOrDefault(id,-1L)<revision){areaRevisions.put(id,revision);if(areaLayer!=null)areaLayer.apply(area);}}
  areaLayer.setVisibility(ReadingOptions.showCaptions(XboxActivity.this)?View.VISIBLE:View.INVISIBLE);String arabic=Status.arabic;
  org.json.JSONObject placed=Status.areaCaptions.get("dialogue");if(!arabic.isEmpty()&&(placed==null||placed.optBoolean("clear"))){if(!caption.getText().toString().equals(arabic))caption.setText(arabic);Ui.fallbackCaption((FrameLayout)caption.getParent(),caption,XboxActivity.this);}
  caption.setVisibility(!ReadingOptions.showCaptions(XboxActivity.this)||arabic.isEmpty()||placed!=null&&!placed.optBoolean("clear")?View.GONE:View.VISIBLE);
   if(now-audioAt>700){applyAudio();audioAt=now;}
  }
  long readRetryMs=reading.active()&&ReadingOptions.translationEnabled(XboxActivity.this)
      ?CaptureService.xboxRetryMs(now):-1;
  boolean canRead=readRetryMs==0;
  boolean editor=!locked&&ReadingCardsActivity.previewActive;
  boolean statusOnly=readRetryMs<0&&!editor&&(resumed||locked)&&!drainingFrame&&now-lastXboxProbe>=1400;
  if(!pending&&(statusOnly||canRead||editor)&&isXbox(browser.getUrl())){
   boolean drainOnly=drainingFrame&&now<nextFrameAt&&!editor;
   float[] captureBounds=drainOnly?null:CaptureService.dialogueBoundsForFrame();
   if(statusOnly)lastXboxProbe=now;
   else if(!drainOnly)nextFrameAt=now+captureDelay();
   String captureFlags="window.__arabicDrainOnly="+drainOnly+";window.__arabicStatusOnly="+statusOnly+";window.__arabicLocked="+locked+
       ";window.__arabicWakeRecovery="+(reading.active()&&(locked&&now<wakeRecoveryUntil||videoMissingAt>0))+";";
   if(!drainOnly&&!statusOnly){
    captureFlags+="window.__arabicCardsFull="+(locked?CaptureService.needsAuxiliaryFrame():fullFrameForCapture())
      +";window.__arabicBounds="+java.util.Arrays.toString(captureBounds==null?ReadingCards.primary(XboxActivity.this):captureBounds)
      +";window.__arabicRegion="+JSONObject.quote(getSharedPreferences("reading",0).getString("region","subtitles"))+";";
   }
   pending=true;pendingAt=now;final int callbackId=++requestId,generation=reading.generation();
   browser.evaluateJavascript(captureFlags+"\n"+script,value->{
    if(callbackId!=requestId)return;pending=false;if(destroyed||!statusOnly&&!reading.accepts(generation)&&!ReadingCardsActivity.previewActive)return;
    try{
     Object raw=new JSONTokener(value).nextValue();if(!(raw instanceof String))return;JSONObject frame=new JSONObject((String)raw);
     String frameStatus=frame.getString("status");
     drainingFrame=!locked&&("WAIT_CAPTURE".equals(frameStatus)||frame.optBoolean("encoding"));
     if(!statusOnly&&(drainingFrame||drainOnly)){
      ui.removeCallbacks(poll);
      ui.postDelayed(poll,drainingFrame?24:Math.max(16,nextFrameAt-SystemClock.elapsedRealtime()));
     }
     switch(frameStatus){
      case "SESSION_FAILED":
       xboxConnectionFailed();break;
      case "VIDEO_READY":
       videoSeen();retryXbox.setVisibility(View.GONE);break;
      case "FRAME":
       videoSeen();retryXbox.setVisibility(View.GONE);
       videoMissingAt=0;wakeRecoveryUntil=0;
       double aspect=frame.optDouble("aspect",0);
       if(aspect>=.5&&aspect<=3&&aspect!=streamAspect){streamAspect=aspect;fitStream();}
       boolean full=frame.optBoolean("full",false);
       boolean admit=reading.active()&&CaptureService.acceptsDirect();
       // No preview consumer while locked. If native backpressure changed while
       // the WebView was encoding, drop the JPEG before doing any Base64 work.
       long frameAge=frame.optLong("ageMs",0), bridgeMs=SystemClock.elapsedRealtime()-now;
       if(admit&&(frameAge>=150||bridgeMs>=250)){
        PipelineLog.event("dialogue","xbox_frame_timing","وقت تجهيز إطار Xbox","","",new JSONObject()
          .put("frame_age_ms",frameAge).put("bridge_roundtrip_ms",bridgeMs).put("locked_capture",locked));
       }
       if(admit||!locked&&full){
        String encoded=frame.getString("image");int comma=encoded.indexOf(',');
        if(comma>0&&encoded.length()<800000){
         byte[] bytes=Base64.decode(encoded.substring(comma+1),Base64.DEFAULT);
         if(admit)CaptureService.directJpeg(bytes,full,0,frameRegion(frame),!locked,frame.optLong("ageMs"));
         else PhoneVideoPreview.jpeg(bytes);
        }
       }
       break;
      case "WAIT_FRAME":case "WAIT_CAPTURE":videoMissingAt=0;break;
      case "CAPTURE_BLOCKED":lastVideoHeartbeat=-1;Status.reportSource("xbox","المشغّل منع القراءة. جرّب مشاركة الشاشة إذا سمح بها النظام.");Status.message="المشغّل يمنع قراءة الفيديو. جرّب مشاركة الشاشة إذا سمح بها النظام.";reading.stop();CaptureService.pauseDirect(true);updateButtons();break;
      case "WAIT_VIDEO":
       lastVideoHeartbeat=-1;
       if(streamAspect!=0){
        long uptime=SystemClock.elapsedRealtime();
        if(videoMissingAt==0)videoMissingAt=uptime;
        else if(uptime-videoMissingAt>=1600){
         streamAspect=0;fitStream();PhoneVideoPreview.clear();CaptureService.xboxVideoUnavailable();
         retryXbox.setVisibility(View.VISIBLE);
        }
       }
       Status.message="بانتظار فيديو Xbox. اختر جهازك وشغّل اللعبة داخل الصفحة.";break;
     }
    }catch(Exception e){Status.message="لم تصل صورة فيديو صالحة. افتح تفاصيل الترجمة من القائمة.";}
   });
  }
  long nextPoll=reading.active()?XboxFramePacing.nextPoll(captureDelay(),nextFrameAt-now,
      pending||editor?-1:readRetryMs):editor?125:200;
  ui.postDelayed(this,nextPoll);
 }};
 private static float[] frameRegion(JSONObject frame){org.json.JSONArray bounds=frame.optJSONArray("dialogueBounds");if(bounds==null||bounds.length()!=4)return null;float[] out=new float[4];for(int i=0;i<4;i++){out[i]=(float)bounds.optDouble(i,Float.NaN);if(!Float.isFinite(out[i])||out[i]<0||out[i]>1)return null;}return out[2]>.01&&out[3]>.01&&out[0]+out[2]<=1.001&&out[1]+out[3]<=1.001?out:null;}
 private int captureDelay(){
  return playbackDelay(ReadingOptions.frameMs(this),getSharedPreferences("reading",0).getBoolean("fastMode",false));
 }
 static int playbackDelay(int configured,boolean fastMode){return Math.max(fastMode?70:105,configured);}
 static boolean fullFrameForCapture(){return ReadingCardsActivity.previewActive||CaptureService.needsAuxiliaryFrame();}
 private static boolean isXbox(String url){try{Uri u=Uri.parse(url);String h=u.getHost();return "https".equals(u.getScheme())&&h!=null&&(h.equals("xbox.com")||h.endsWith(".xbox.com"));}catch(Exception e){return false;}}
 @Override public void onCreate(Bundle saved){super.onCreate(saved);getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);getWindow().setStatusBarColor(Ui.BG);getWindow().setNavigationBarColor(Ui.BG);
  LiveTools.attach(this);proximity=new ProximityDisplay(this,()->{
   if(destroyed||browser==null||!reading.requested())return;
   if(lockedSession()){
    wakeRecoveryUntil=SystemClock.elapsedRealtime()+5000;
    requestId++;pending=false;drainingFrame=false;nextFrameAt=0;
    ui.removeCallbacks(backgroundPause);
    pauseForBackground();
   }else if(resumed){
    releaseLockedWake();
    browser.updatePlaybackVisibility();
    ui.removeCallbacks(poll);ui.post(poll);
   }
  });
  IntentFilter powerEvents=new IntentFilter(Intent.ACTION_SCREEN_OFF);
  powerEvents.addAction(Intent.ACTION_SCREEN_ON);
  powerEvents.addAction(Intent.ACTION_USER_PRESENT);
  if(Build.VERSION.SDK_INT>=33)registerReceiver(screenPower,powerEvents,Context.RECEIVER_NOT_EXPORTED);
  else registerReceiver(screenPower,powerEvents);
  phoneMuted=getPreferences(0).getBoolean("phoneMuted",true);
  LinearLayout root=Ui.column(this);root.setBackgroundColor(Ui.BG);root.setPadding(Ui.dp(this,10),Ui.dp(this,4),Ui.dp(this,10),Ui.dp(this,6));
  LinearLayout heading=new LinearLayout(this);heading.setGravity(Gravity.CENTER_VERTICAL);TextView title=Ui.text(this,"Xbox · بدون كاميرا",16);heading.addView(title,new LinearLayout.LayoutParams(0,-2,1));
  Button display=new Button(this);display.setText("الشاشة");display.setMinHeight(Ui.dp(this,48));display.setOnClickListener(v->openTools(SecondScreenActivity.class));heading.addView(display,new LinearLayout.LayoutParams(Ui.dp(this,88),-2));
  proximityButton=new Button(this);
  proximityButton.setText("حساس القرب");
  proximityButton.setContentDescription("إطفاء الشاشة بحساس القرب");
  proximityButton.setOnClickListener(v->toggleProximity());
  heading.addView(proximityButton,new LinearLayout.LayoutParams(-2,Ui.dp(this,48)));
  Button menu=new Button(this);menu.setText("⋮");menu.setTextSize(20);menu.setPadding(0,0,0,0);menu.setContentDescription("خيارات الجلسة");menu.setOnClickListener(v->menu(menu));heading.addView(menu,new LinearLayout.LayoutParams(Ui.dp(this,48),Ui.dp(this,48)));root.addView(heading);
  LinearLayout controls=new LinearLayout(this);controls.setTag("session-transport");controls.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);controls.setOrientation(LinearLayout.HORIZONTAL);
  startButton=Ui.button(this,controls,"بدء الترجمة",true,()->{reading.start();lockEligible=true;updateButtons();Status.message="جارٍ قراءة فيديو Xbox…";});weight(startButton,1);
  stopButton=Ui.button(this,controls,"إيقاف",false,()->{reading.stop();proximity.stop();proximityButton.setSelected(false);releaseLockedWake();requestId++;pending=false;drainingFrame=false;CaptureService.pauseDirect(true);updateButtons();Status.message="الترجمة متوقفة بطلبك.";});weight(stopButton,.65f);
  soundButton=Ui.button(this,controls,"",false,()->{phoneMuted=!phoneMuted;getPreferences(0).edit().putBoolean("phoneMuted",phoneMuted).apply();applyAudio();updateButtons();});weight(soundButton,1.4f);root.addView(controls);updateButtons();
  root.addView(new ConnectionBar(this));
  retryXbox=Ui.button(this,root,"إعادة اتصال Xbox",false,this::retryXboxConnection);
  retryXbox.setVisibility(View.GONE);
  status=Ui.text(this,"اختر جهاز Xbox، ثم اضغط بدء الترجمة بعد ظهور اللعبة.",12);status.setMaxLines(3); // Details remain available from the session menu; fixed ConnectionBar stays visible.
  FrameLayout video=new FrameLayout(this);videoHost=video;root.addView(video,new LinearLayout.LayoutParams(-1,0,1));
  areaLayer=new AreaCaptionLayer(this);
  createBrowser();
  video.addView(areaLayer,new FrameLayout.LayoutParams(-1,-1));video.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob)->{if(r-l!=or-ol||b-t!=ob-ot)fitStream();});
  caption=Ui.text(this,"",19);caption.setGravity(Gravity.CENTER);caption.setTextDirection(View.TEXT_DIRECTION_RTL);caption.setPadding(Ui.dp(this,12),Ui.dp(this,8),Ui.dp(this,12),Ui.dp(this,8));caption.setBackground(Ui.background(this,0xee0b111c));caption.setVisibility(View.GONE);
  FrameLayout.LayoutParams cp=new FrameLayout.LayoutParams(-1,-2,Gravity.BOTTOM);cp.setMargins(Ui.dp(this,8),0,Ui.dp(this,8),Ui.dp(this,8));video.addView(caption,cp);
  dashboard=new SessionDashboard(this,root,video);dashboard.status(status);
  sessionContent=new FrameLayout(this);
  sessionContent.setBackgroundColor(Ui.BG);
  sessionContent.addView(root,new FrameLayout.LayoutParams(-1,-1));
  PhoneInsets.fit(sessionContent);setContentView(sessionContent);
  try{script=asset("xbox-frame.js");audioScript=asset("phone-audio.js");}catch(Exception e){Status.message="تعذر تحميل قارئ الفيديو.";finish();return;}
  startForegroundService(new Intent(this,CaptureService.class).setAction("direct"));browser.loadUrl(XBOX_REMOTE_PLAY);
 }
 private void createBrowser(){
  browser=new XboxWebView(this,this::keepRendererVisible);browser.setBackgroundColor(Color.BLACK);WebSettings settings=browser.getSettings();settings.setJavaScriptEnabled(true);settings.setDomStorageEnabled(true);settings.setMediaPlaybackRequiresUserGesture(false);settings.setAllowFileAccess(false);settings.setAllowContentAccess(false);settings.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);settings.setSafeBrowsingEnabled(true);
  CookieManager.getInstance().setAcceptCookie(true);CookieManager.getInstance().setAcceptThirdPartyCookies(browser,true);
  browser.setWebViewClient(new WebViewClient(){
   @Override public boolean shouldOverrideUrlLoading(WebView view,WebResourceRequest request){return !"https".equals(request.getUrl().getScheme());}
   @Override public void onReceivedError(WebView view,WebResourceRequest request,WebResourceError error){
    if(request.isForMainFrame()&&isXbox(request.getUrl().toString()))xboxConnectionFailed();
   }
   @Override public boolean onRenderProcessGone(WebView view,RenderProcessGoneDetail detail){
    if(view!=browser)return true;
    rendererStopped(detail.didCrash());
    return true;
   }
   @Override public void onPageFinished(WebView view,String url){if(!isXbox(url))Status.message="أكمل الدخول في صفحة Microsoft الرسمية.";else applyAudio();}
  });browser.setWebChromeClient(new WebChromeClient(){@Override public void onPermissionRequest(PermissionRequest request){request.deny();}});
  viewport=new XboxViewport(this,browser);videoHost.addView(viewport,0,new FrameLayout.LayoutParams(-1,-1));
 }
 private void rendererStopped(boolean crashed){
  XboxWebView failed=browser;
  browser=null;
  if(viewport!=null){videoHost.removeView(viewport);viewport.removeAllViews();viewport=null;}
  failed.destroy();
  requestId++;pending=false;drainingFrame=false;nextFrameAt=0;videoMissingAt=0;streamAspect=0;
  closeCardEditor();
  PhoneVideoPreview.clear();CaptureService.xboxVideoUnavailable();
  PipelineLog.event("dialogue","xbox_renderer_closed",crashed?"توقف مشغّل فيديو Xbox":"أوقف أندرويد مشغّل Xbox","");
  retryXbox.setVisibility(View.VISIBLE);
  lastVideoHeartbeat=-1;Status.reportSource("xbox","توقف مشغّل Xbox. جرّب إعادة الاتصال من المصدر.");
  Status.message="توقف مشغّل Xbox. اضغط إعادة الاتصال لفتح الجلسة.";
  long now=SystemClock.elapsedRealtime();
  if(resumed&&now-lastRendererRestart>=60_000){
   lastRendererRestart=now;
   ui.post(()->{if(!destroyed&&browser==null&&resumed)retryXboxConnection();});
  }
 }
 private void xboxConnectionFailed(){
  lastVideoHeartbeat=-1;Status.reportSource("xbox","تعذر اتصال Xbox. تأكد من أن الجهاز متصل ثم أعد المحاولة.");
  Status.message="تعذر بدء جلسة Xbox. أعد فتح Remote Play وتحقق من اتصال الجهاز.";
  if(retryXbox.getVisibility()!=View.VISIBLE){
   retryXbox.setVisibility(View.VISIBLE);
   CaptureService.xboxVideoUnavailable();
  }
 }
 private void retryXboxConnection(){
  requestId++;pending=false;drainingFrame=false;nextFrameAt=0;videoMissingAt=0;streamAspect=0;lastXboxProbe=0;
  retryXbox.setVisibility(View.GONE);
  PhoneVideoPreview.clear();CaptureService.xboxVideoUnavailable();
  if(browser==null)createBrowser();
  fitStream();ui.removeCallbacks(poll);ui.post(poll);
  browser.loadUrl(XBOX_REMOTE_PLAY);
  lastVideoHeartbeat=-1;Status.clearSource("xbox");
  Status.message="يُفتح Xbox Remote Play مجددًا. اختر جهازك بعد تحميل الصفحة.";
 }
 private void fitStream(){
  if(videoHost==null||browser==null||videoHost.getWidth()==0||videoHost.getHeight()==0)return;
  int width=videoHost.getWidth(),height=videoHost.getHeight();
  if(streamAspect>0){
   width=Math.min(width,(int)Math.round(height*streamAspect));
   height=Math.min(height,(int)Math.round(width/streamAspect));
  }
  FrameLayout.LayoutParams current=(FrameLayout.LayoutParams)areaLayer.getLayoutParams();
  if(current.width!=width||current.height!=height||current.gravity!=Gravity.CENTER)
   areaLayer.setLayoutParams(new FrameLayout.LayoutParams(width,height,Gravity.CENTER));
 }
 private String asset(String name)throws IOException{try(InputStream in=getAssets().open(name)){ByteArrayOutputStream out=new ByteArrayOutputStream();byte[] b=new byte[4096];int n;while((n=in.read(b))!=-1)out.write(b,0,n);return out.toString(StandardCharsets.UTF_8.name());}}
 private void applyAudio(){if(browser!=null&&audioScript!=null&&isXbox(browser.getUrl()))browser.evaluateJavascript("window.__arabicPhoneMuted="+phoneMuted+";\n"+audioScript,null);}
 private void menu(View anchor){PopupMenu menu=new PopupMenu(this,anchor);
  menu.getMenu().add("إعادة اتصال Xbox").setOnMenuItemClickListener(item->{retryXboxConnection();return true;});
  menu.getMenu().add("فتح Xbox Remote Play في المتصفح").setOnMenuItemClickListener(item->{
   try{startActivity(new Intent(Intent.ACTION_VIEW,Uri.parse(XBOX_REMOTE_PLAY)));}catch(ActivityNotFoundException ignored){}
   return true;
  });
  menu.getMenu().add("إطفاء بحساس القرب / حماية OLED").setOnMenuItemClickListener(item->{displayOptions();return true;});
  android.view.MenuItem lock=menu.getMenu().add("متابعة الترجمة عند قفل الشاشة");
  lock.setCheckable(true).setChecked(keepAtLock());
  lock.setOnMenuItemClickListener(item->{
   boolean enabled=!item.isChecked();
   item.setChecked(enabled);
   getSharedPreferences("reading",0).edit().putBoolean("screenOffXbox",enabled).apply();
   if(!enabled)releaseLockedWake();
   return true;
  });
  android.view.MenuItem dialogueOnly=menu.getMenu().add("الحوار فقط — تجاهل قوائم Xbox وأسماء الطاقم المعروفة");dialogueOnly.setCheckable(true).setChecked(getSharedPreferences("reading",0).getBoolean("dialogueOnly",true));dialogueOnly.setOnMenuItemClickListener(item->{boolean on=!item.isChecked();getSharedPreferences("reading",0).edit().putBoolean("dialogueOnly",on).apply();CaptureService.readingChanged();Status.message=on?"تنقية الحوار مفعّلة؛ قوائم Xbox لا تُرسل للمحرك.":"تنقية الحوار متوقفة؛ اختر القوائم لترجمتها.";return true;});
  menu.getMenu().add("مناطق القراءة والبطاقات").setOnMenuItemClickListener(item->{openTools(ReadingCardsActivity.class);return true;});
  menu.getMenu().add("التوقيت وتحسين السرعة").setOnMenuItemClickListener(item->{openTools(TimingActivity.class);return true;});menu.getMenu().add("سجل الحوارات / تصدير حزمة").setOnMenuItemClickListener(item->{openTools(HistoryActivity.class);return true;});menu.getMenu().add("محرك الترجمة / AI").setOnMenuItemClickListener(item->{openTools(AiSettingsActivity.class);return true;});menu.getMenu().add("اختبار إرسال إلى الشاشة").setOnMenuItemClickListener(item->{if(!CaptureService.screenTest())Status.message="خدمة الربط غير جاهزة.";return true;});menu.getMenu().add("تفاصيل الترجمة والربط").setOnMenuItemClickListener(item->{new AlertDialog.Builder(this).setTitle("تفاصيل الترجمة").setMessage("IP: "+Status.address()+"\nالرمز: "+Status.code+"\nشاشات: "+Status.clients+" | صور مقروءة: "+Status.framesRead+"\n"+Status.metrics+"\n"+Status.cloudMetrics+"\nالنص الخام: "+Status.rawOcr+"\nالحوار المقبول: "+Status.observedOcr+"\nالعربية: "+Status.arabic).setPositiveButton("إغلاق",null).show();return true;});
  menu.getMenu().add("مساعدة صوت الشاشة").setOnMenuItemClickListener(item->{new AlertDialog.Builder(this).setTitle("الصوت من الشاشة").setMessage("زر الصوت هنا يغيّر صوت فيديو الجوال فقط. في تطبيق الشاشة فعّل صوت HDMI.\nإذا كتم Xbox السماعات أثناء Remote Play، راجع Xbox: Settings > General > Volume & audio output > Additional options، وألغِ Mute speaker audio when headset attached إن كان مفعّلًا. لا يغيّر التطبيق مستوى صوت التلفزيون أو إعداد Xbox.").setPositiveButton("إغلاق",null).show();return true;});
  menu.getMenu().add("إنهاء جلسة Xbox والعودة").setOnMenuItemClickListener(item->{finish();return true;});menu.show();
 }
 private void weight(Button b,float value){LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,-2,value);p.setMargins(Ui.dp(this,3),0,Ui.dp(this,3),0);b.setLayoutParams(p);b.setTextSize(13);}
 private void toggleProximity(){
  if(proximity.active()){
   proximity.stop();proximityButton.setSelected(false);Status.message="أُوقف حساس القرب.";return;
  }
  if(!proximity.supported()){
   new AlertDialog.Builder(this).setMessage("هذا الجهاز لا يدعم إطفاء الشاشة بحساس القرب.")
    .setPositiveButton("حسنًا",null).show();return;
  }
  exitDarkMode();
  boolean enabled=proximity.start();
  proximityButton.setSelected(enabled);
  Status.message=enabled?"غطِّ حساس القرب لإطفاء الشاشة واكشفه لإعادتها.":"تعذر تشغيل حساس القرب.";
 }
 private void displayOptions(){
  String[] choices={proximity.active()?"إيقاف حساس القرب":"إطفاء الشاشة بحساس القرب — تجريبي","تعتيم OLED أسود — الشاشة تبقى مشغلة"};
  new AlertDialog.Builder(this).setTitle("شاشة الجوال أثناء الترجمة").setItems(choices,(dialog,which)->{
   if(which==1){proximity.stop();proximityButton.setSelected(false);enterDarkMode();return;}
   if(proximity.active()){proximity.stop();proximityButton.setSelected(false);Status.message="أُوقف وضع حساس القرب.";return;}
   if(!proximity.supported()){new AlertDialog.Builder(this).setMessage("النظام لا يعلن دعم إطفاء الشاشة بحساس القرب. يمكنك استخدام التعتيم الأسود.").setPositiveButton("حسنًا",null).show();return;}
   new AlertDialog.Builder(this).setTitle("تجربة حساس القرب").setMessage("ابدأ الترجمة أولًا. بعد التفعيل غطِّ حساس القرب أعلى الهاتف؛ النظام يطفئ اللوحة ويعيدها عند كشف الحساس، بدون قفل الجهاز. اختبر وصول ترجمة جديدة للتلفزيون لمدة دقيقة. استمرار فيديو Xbox أثناء الإطفاء يعتمد على جهازك. الخروج من التطبيق يلغي الوضع. لا تضغط زر القفل.")
    .setPositiveButton("تفعيل",(d,w)->{exitDarkMode();boolean enabled=proximity.start();proximityButton.setSelected(enabled);Status.message=enabled?"حساس القرب مفعّل: غطِّ الحساس لإطفاء اللوحة؛ اكشفه لإعادتها.":"تعذر تفعيل حساس القرب على هذا الجهاز.";}).setNegativeButton("إلغاء",null).show();
  }).show();
 }
 void enterDarkMode(){
  if(darkCover!=null)return;
  new AlertDialog.Builder(this).setTitle("تعتيم الجوال أثناء Xbox").setMessage("تجريبي: يخفي الواجهة بخلفية سوداء ويخفض السطوع، لكنه لا يقفل الشاشة. قد يقلل عرض العناصر الثابتة على OLED؛ ليس ضمانًا ضد الاحتراق. جرّب أن الترجمة تستمر على الشاشة. اضغط مطولًا على السواد للعودة، أو رجوع. لا تستخدم زر قفل الجوال.")
   .setPositiveButton("تعتيم",(dialog,which)->{
    previousBrightness=getWindow().getAttributes().screenBrightness;previousSystemUi=getWindow().getDecorView().getSystemUiVisibility();
    darkCover=new View(this);darkCover.setBackgroundColor(Color.BLACK);darkCover.setContentDescription("اضغط مطولًا لإلغاء التعتيم");darkCover.setOnLongClickListener(view->{exitDarkMode();return true;});darkCover.setOnClickListener(view->{});
    ((android.view.ViewGroup)findViewById(android.R.id.content)).addView(darkCover,new android.view.ViewGroup.LayoutParams(-1,-1));
    WindowManager.LayoutParams attrs=getWindow().getAttributes();attrs.screenBrightness=.01f;getWindow().setAttributes(attrs);
    if(Build.VERSION.SDK_INT>=30){android.view.WindowInsetsController bars=getWindow().getInsetsController();if(bars!=null){bars.setSystemBarsBehavior(android.view.WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);bars.hide(android.view.WindowInsets.Type.systemBars());}}
    else getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_FULLSCREEN|View.SYSTEM_UI_FLAG_HIDE_NAVIGATION|View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY);
   }).setNegativeButton("إلغاء",null).show();
 }
 private void exitDarkMode(){if(darkCover==null)return;((android.view.ViewGroup)darkCover.getParent()).removeView(darkCover);darkCover=null;WindowManager.LayoutParams attrs=getWindow().getAttributes();attrs.screenBrightness=previousBrightness;getWindow().setAttributes(attrs);
  if(Build.VERSION.SDK_INT>=30){android.view.WindowInsetsController bars=getWindow().getInsetsController();if(bars!=null)bars.show(android.view.WindowInsets.Type.systemBars());}else getWindow().getDecorView().setSystemUiVisibility(previousSystemUi);
 }
 private void updateButtons(){if(startButton!=null)startButton.setEnabled(!reading.requested());if(stopButton!=null)stopButton.setEnabled(reading.requested());if(soundButton!=null)soundButton.setText(phoneMuted?"صوت الجوال: مكتوم":"صوت الجوال: مسموع");}
 @Override protected void onResume(){super.onResume();ui.removeCallbacks(backgroundPause);releaseLockedWake();resumed=true;lockEligible=true;reading.resume();toolsOpen=false;if(reading.requested())Status.message="استؤنفت قراءة الفيديو.";if(browser!=null){browser.updatePlaybackVisibility();browser.onResume();}ui.removeCallbacks(poll);ui.post(poll);}
 void prepareTools(){toolsOpen=true;if(dashboard!=null)dashboard.compact();}
 private void openTools(Class<? extends Activity> target){
  if(target==ReadingCardsActivity.class)editCards();else LiveTools.open(this,target);
 }
 void setWideMode(boolean wide){
  if(wide){
   originalOrientation=getRequestedOrientation();
   setRequestedOrientation(android.content.pm.ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE);
  }else setRequestedOrientation(originalOrientation);
 }
 void editCards(){
  if(cardEditor!=null)return;
  cardEditor=new ReadingCardPanel(this,this::closeCardEditor);
  ReadingCardsActivity.previewActive=true;
  sessionContent.addView(cardEditor,new FrameLayout.LayoutParams(-1,-1));
 }
 private void closeCardEditor(){
  if(cardEditor==null)return;
  ((ViewGroup)cardEditor.getParent()).removeView(cardEditor);
  cardEditor=null;
  ReadingCardsActivity.previewActive=false;
 }
 void resumeFromTools(){if(destroyed||!toolsOpen)return;reading.resume();if(browser!=null){browser.updatePlaybackVisibility();browser.onResume();}ui.removeCallbacks(poll);ui.post(poll);}
 private void releaseLockedWake(){
  if(lockedWake==null)return;
  if(lockedWake.isHeld())lockedWake.release();
  lockedWake=null;
 }
 void pauseForBackground(){
  if(destroyed)return;
  if(lockedSession()&&browser!=null){
   if(lockedWake==null){
    lockedWake=getSystemService(android.os.PowerManager.class)
     .newWakeLock(android.os.PowerManager.PARTIAL_WAKE_LOCK,"Dex:XboxTranslation");
    lockedWake.acquire(4*60*60*1000L);
   }
   reading.resume();
   browser.updatePlaybackVisibility();
   browser.onResume();
   ui.removeCallbacks(poll);
   ui.post(poll);
   return;
  }
  lockEligible=false;lockTransitionUntil=0;
  if(proximity!=null){proximity.stop();if(proximityButton!=null)proximityButton.setSelected(false);}
  releaseLockedWake();
  reading.pause();requestId++;pending=false;drainingFrame=false;CaptureService.pauseDirect();
  ui.removeCallbacks(poll);
  if(browser!=null){browser.updatePlaybackVisibility();browser.onPause();}
 }

 @Override protected void onNewIntent(Intent intent){
  super.onNewIntent(intent);
  if(intent.getBooleanExtra(EDIT_CARDS,false))editCards();
 }
 @Override protected void onActivityResult(int request,int result,Intent data){super.onActivityResult(request,result,data);if(request==LiveTools.REQUEST)toolsOpen=false;if(cardEditor!=null)cardEditor.onActivityResult(request,result,data);}
 @Override protected void onPause(){
  resumed=false;
  lockTransitionUntil=SystemClock.elapsedRealtime()+600;
  if(!toolsOpen){
   ui.removeCallbacks(backgroundPause);
   if(lockedSession()||!keepAtLock()||!reading.requested())pauseForBackground();
   else ui.postDelayed(backgroundPause,600);
  }
  super.onPause();
 }
 @Override public void onBackPressed(){if(cardEditor!=null){closeCardEditor();return;}if(dashboard!=null&&dashboard.expanded()){dashboard.compact();return;}if(darkCover!=null){exitDarkMode();return;}if(reading.requested()){openTools(MainActivity.class);return;}if(browser!=null&&browser.canGoBack())browser.goBack();else super.onBackPressed();}
 @Override public void onConfigurationChanged(android.content.res.Configuration config){super.onConfigurationChanged(config);if(dashboard!=null)dashboard.reflow();}
 @Override protected void onDestroy(){closeCardEditor();unregisterReceiver(screenPower);releaseLockedWake();LiveTools.detach(this);if(proximity!=null)proximity.stop();exitDarkMode();destroyed=true;ui.removeCallbacksAndMessages(null);CaptureService.pauseDirect(true);if(browser!=null){browser.stopLoading();browser.destroy();}super.onDestroy();}
}
