// SPDX-License-Identifier: AGPL-3.0-only
// TvView HDMI approach adapted from Sefflex/GameTranslator, derived from CouchSubs.
package dev.arabicgames.tv;
import android.app.*;
import android.content.*;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.media.*;
import android.media.tv.*;
import android.os.*;
import android.text.InputType;
import android.view.*;
import android.widget.*;
import dev.arabicgames.Pairing;
import dev.arabicgames.LanEndpoint;
import dev.arabicgames.NativePinnedLanClient;
import dev.arabicgames.SecureSseReader;
import org.json.JSONObject;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.*;

public final class MainActivity extends Activity {
 private double currentLineHeight=Double.NaN;
 private JSONObject remoteStyle=new JSONObject(),appearance=new JSONObject();private JSONObject currentCaptionBox;private boolean customCaption;
 private boolean sourcePlacement;private String captionPositionKey="";private int videoTicket,videoRetries;private boolean videoAvailable;
 private String tunedInput;private boolean resumed,restoreHdmi;private int resumeTicket;private TvInputManager inputManager;
 private final TvInputManager.TvInputCallback inputChanges=new TvInputManager.TvInputCallback(){
  @Override public void onInputAdded(String id){inputsChanged();}
  @Override public void onInputRemoved(String id){if(id.equals(tunedInput)){tunedInput=null;restoreHdmi=true;}inputsChanged();}
  @Override public void onInputUpdated(String id){inputsChanged();}
  @Override public void onInputStateChanged(String id,int state){inputsChanged();}
 };
 private TvView.TvInputCallback videoCallbacks;
 private AreaCaptionLayer areaLayer;
 private View earlyCover;
 private TvView tv;private LinearLayout panel,connectionPanel;private ScrollView panelWindow;private View panelGlow;
 private TextView subtitle,status,received,hdmiStatus;private Button menuHandle;private int swallowedKey=-1;private android.window.OnBackInvokedCallback backCallback;
 private EditText host,code;private Spinner input;private CheckBox desktop,audio;
 private AudioManager audioManager;private AudioFocusRequest audioFocus;
 private final Handler ui=new Handler(Looper.getMainLooper());
 private final List<TvInputInfo> inputs=new ArrayList<>();
 private String receiverId,lastArabic="";private int drops,subtitleCount;
 private final ScheduledExecutorService poller=Executors.newSingleThreadScheduledExecutor();private ScheduledFuture<?> pollTask;
 private volatile HttpURLConnection pollingConnection;private long acceptedRevision,manualTestUntil;
 private boolean discovering;private DesktopPairing desktopPairing;private TextView screenCode;private android.net.wifi.WifiManager.MulticastLock pairingLock;
 private volatile HttpURLConnection connection;private volatile int session;private volatile boolean destroyed;
 private volatile boolean secureMode;private volatile long legacyAllowedUntil;
 private volatile NativePinnedLanClient secureClient;
 private volatile NativePinnedLanClient.Response secureResponse;
 private final Runnable legacyExpiry=()->{if(!secureMode&&android.os.SystemClock.elapsedRealtime()>=legacyAllowedUntil){stopLegacyTransport();status.setText("انتهى السماح للاتصال غير المشفر. اختر الربط الآمن أو اسمح مؤقتًا من جديد.");}};
 private boolean legacyConsentActive(){return !secureMode&&android.os.SystemClock.elapsedRealtime()<legacyAllowedUntil;}
 private final Runnable hide=()->subtitle.setVisibility(View.INVISIBLE);
 @Override public void onCreate(Bundle saved){super.onCreate(saved);getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
  if(!getPreferences(0).getBoolean("followSource091",false))getPreferences(0).edit().putBoolean("followSource091",true).putBoolean("localCaptionStyle",false).putBoolean("localCaptionPosition",false).apply();
  secureMode=getPreferences(0).getBoolean("secureLanV2",false);
  receiverId=getPreferences(0).getString("receiverId",null);if(receiverId==null){receiverId=UUID.randomUUID().toString();getPreferences(0).edit().putString("receiverId",receiverId).apply();}
  audioManager=getSystemService(AudioManager.class);audioFocus=new AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build()).setOnAudioFocusChangeListener(change->{if(tv!=null)tv.setStreamVolume(resumed&&audio!=null&&audio.isChecked()?(change==AudioManager.AUDIOFOCUS_GAIN?1f:change==AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK?.25f:0f):0f);},ui).build();
  FrameLayout root=new FrameLayout(this);root.setBackgroundColor(Color.BLACK);tv=new TvView(this);tv.setTag("hdmi-view");tv.setFocusable(false);tv.setFocusableInTouchMode(false);tv.setDescendantFocusability(ViewGroup.FOCUS_BLOCK_DESCENDANTS);root.addView(tv,new FrameLayout.LayoutParams(-1,-1));
  videoCallbacks=new TvView.TvInputCallback(){
   @Override public void onVideoAvailable(String id){if(!id.equals(tunedInput))return;restoreHdmi=false;videoAvailable=true;videoTicket++;videoRetries=0;hdmiStatus.setText("✓ صورة HDMI جاهزة");restoreAudio();}
   @Override public void onConnectionFailed(String id){if(!id.equals(tunedInput))return;tunedInput=null;restoreHdmi=true;hdmiStatus.setText("تعذر استرجاع جلسة HDMI؛ جارٍ إصلاح المدخل المحفوظ.");scheduleVideoRecovery();}
   @Override public void onVideoUnavailable(String id,int reason){if(!id.equals(tunedInput))return;videoAvailable=false;restoreHdmi=true;hdmiStatus.setText("تغيّرت إشارة HDMI ("+reason+")؛ بانتظار الصورة…");scheduleVideoRecovery();}
   @Override public void onDisconnected(String id){if(!id.equals(tunedInput))return;videoAvailable=false;tunedInput=null;restoreHdmi=true;scheduleVideoRecovery();}
  };tv.setCallback(videoCallbacks);
  subtitle=label("",20);subtitle.setTypeface(android.graphics.Typeface.createFromAsset(getAssets(),"fonts/NotoSansArabic.ttf"));subtitle.setMaxWidth((int)(getResources().getDisplayMetrics().widthPixels*.84));subtitle.setPadding(dp(12),dp(5),dp(12),dp(5));subtitle.setGravity(Gravity.CENTER);subtitle.setTextDirection(View.TEXT_DIRECTION_RTL);subtitle.setVisibility(View.INVISIBLE);applySubtitleStyle();
  FrameLayout.LayoutParams sub=new FrameLayout.LayoutParams(-2,-2,Gravity.BOTTOM|Gravity.CENTER_HORIZONTAL);sub.bottomMargin=dp(28);root.addView(subtitle,sub);applySubtitleStyle();
  areaLayer=new AreaCaptionLayer(this);root.addView(areaLayer,new FrameLayout.LayoutParams(-1,-1));
  panel=column();panel.setPadding(dp(14),dp(12),dp(14),dp(12));GradientDrawable bg=new GradientDrawable();bg.setColor(0xf00b0d16);bg.setCornerRadius(dp(14));panel.setBackground(bg);
  panel.addView(label("الترجمة العربية · "+BuildConfig.VERSION_NAME,18));status=label("اربط الجوال لبدء الاستقبال.",13);status.setMaxLines(3);panel.addView(status);
  received=label("آخر ترجمة: —",12);received.setMaxLines(3);received.setTextColor(0xff72e2b1);panel.addView(received);
  button(panel,"اكتشاف الجوال أو الكمبيوتر",this::discoverDesktop);
  button(panel,"إصلاح الاتصال",this::repairConnection);
  button(panel,"إعدادات الربط ▾",()->{connectionPanel.setVisibility(connectionPanel.getVisibility()==View.VISIBLE?View.GONE:View.VISIBLE);if(connectionPanel.getVisibility()==View.VISIBLE)host.requestFocus();});
  connectionPanel=column();host=new EditText(this);host.setHint("عنوان الجوال مثل 192.168.0.118");host.setTextSize(14);host.setSingleLine();host.setTextDirection(View.TEXT_DIRECTION_LTR);host.setInputType(InputType.TYPE_CLASS_PHONE);host.setText(getPreferences(0).getString("host",""));connectionPanel.addView(host);
  code=new EditText(this);code.setHint("رمز الربط — 8 أرقام");code.setTextSize(14);code.setSingleLine();code.setTextDirection(View.TEXT_DIRECTION_LTR);code.setInputType(InputType.TYPE_CLASS_NUMBER);code.setText(getPreferences(0).getString("code",""));connectionPanel.addView(code);
  desktop=new CheckBox(this);desktop.setText("مصدر كمبيوتر (بدون رمز الجوال)");desktop.setTextSize(12);desktop.setOnCheckedChangeListener((b,c)->code.setEnabled(!c));desktop.setChecked(getPreferences(0).getBoolean("desktop",false));connectionPanel.addView(desktop);
  button(connectionPanel,"ربط قديم مؤقت (غير مشفر)",this::connect);panel.addView(connectionPanel);
  connectionPanel.setVisibility(host.getText().toString().isEmpty()||!desktop.isChecked()&&!Pairing.validCode(code.getText().toString())?View.VISIBLE:View.GONE);
  input=new Spinner(this);refreshInputs();panel.addView(input);hdmiStatus=label("اختر HDMI ثم عرض اللعبة.",12);panel.addView(hdmiStatus);
  button(panel,"عرض اللعبة عبر HDMI",()->{if(tune())hidePanel();});
  button(panel,"إصلاح صورة HDMI السوداء",()->{videoRetries=0;repairVideo();});
  audio=new CheckBox(this);audio.setText("تشغيل صوت HDMI من الشاشة");audio.setTextSize(13);audio.setChecked(getPreferences(0).getBoolean("hdmiAudio",true));audio.setOnCheckedChangeListener((b,on)->{getPreferences(0).edit().putBoolean("hdmiAudio",on).apply();restoreAudio();});panel.addView(audio);
  LinearLayout actions=new LinearLayout(this);actions.setOrientation(LinearLayout.HORIZONTAL);actions.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);
  Button test=button(actions,"اختبار العربية",()->testLocal("اختبار محلي للشاشة — الحروف متصلة؟"));test.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));
  Button close=button(actions,"عودة للعب",this::hidePanel);close.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));panel.addView(actions);
  TextView hint=label("OK يفتح اللوحة · رجوع يخفيها · الأحمر يختبر العربية",11);hint.setTextColor(0xffa9b8ca);connectionPanel.addView(hint);
  button(connectionPanel,"خروج من التطبيق",this::finish);
  button(panel,"حجم وخلفية الترجمة",this::subtitleSettings);
  panelGlow=new View(this);panelGlow.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
  root.addView(panelGlow,new FrameLayout.LayoutParams(0,0,Gravity.TOP|Gravity.LEFT));
  panelWindow=new PanelScroll(this);panelWindow.addView(panel);int w=Math.min(dp(370),(int)(getResources().getDisplayMetrics().widthPixels*.45));FrameLayout.LayoutParams pp=new FrameLayout.LayoutParams(w,-2,Gravity.TOP|Gravity.LEFT);pp.setMargins(dp(16),dp(16),dp(16),dp(16));root.addView(panelWindow,pp);
  panelWindow.addOnLayoutChangeListener((view,left,top,right,bottom,ol,ot,orr,ob)->{
   if(left==ol&&top==ot&&right==orr&&bottom==ob)return;
   FrameLayout.LayoutParams glow=new FrameLayout.LayoutParams(right-left,bottom-top,Gravity.TOP|Gravity.LEFT);
   glow.leftMargin=left;glow.topMargin=top;panelGlow.setLayoutParams(glow);
  });
  // Primary TV actions remain visible above the optional setup panel.
  TextView title=(TextView)panel.getChildAt(0);panel.removeAllViews();
  LinearLayout toolbar=new LinearLayout(this);toolbar.setLayoutDirection(View.LAYOUT_DIRECTION_LTR);toolbar.setGravity(Gravity.CENTER_VERTICAL);
  Button updates=button(toolbar,"↓",()->startActivity(new android.content.Intent(this,dev.arabicgames.update.UpdateActivity.class)));
  updates.setContentDescription("التحديثات");updates.setTag("tv-update-icon");updates.setPadding(0,0,0,0);
  updates.setLayoutParams(new LinearLayout.LayoutParams(dp(42),dp(40)));
  title.setGravity(Gravity.RIGHT|Gravity.CENTER_VERTICAL);
  toolbar.addView(title,new LinearLayout.LayoutParams(0,-2,1));panel.addView(toolbar);
  TextView keys=label("الأسهم عند إخفاء القائمة · ↑↓ الموضع · →← حجم الخط",12);
  keys.setTextColor(0xffc7dbef);keys.setPadding(0,dp(3),0,dp(8));panel.addView(keys);
  panel.addView(status);panel.addView(hdmiStatus);panel.addView(received);
  screenCode=label("رمز الشاشة: اضغط عرض الرمز للربط من الجوال أو الكمبيوتر",14);screenCode.setTag("screen-code");screenCode.setTextDirection(View.TEXT_DIRECTION_LTR);screenCode.setTextAlignment(View.TEXT_ALIGNMENT_CENTER);panel.addView(screenCode);
  LinearLayout pairingActions=actionRow();button(pairingActions,"عرض رمز الشاشة",this::showScreenCode).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));Button discover=button(pairingActions,"اكتشاف الجوال أو الكمبيوتر",this::discoverDesktop);discover.setTag("discover-primary");discover.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));panel.addView(pairingActions);
  Button secureButton=button(panel,"ربط آمن بالكمبيوتر · تجريبي",this::showSecureEnrollment);secureButton.setTag("secure-lan-primary");
  LinearLayout repairs=actionRow();button(repairs,"إصلاح الاتصال",this::repairConnection).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));Button black=button(repairs,"إصلاح صورة HDMI السوداء",()->{videoRetries=0;repairVideo();});black.setTag("black-screen-primary");black.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));panel.addView(repairs);
  panel.addView(input);LinearLayout display=actionRow();button(display,"عرض اللعبة عبر HDMI",()->{if(tune())hidePanel();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));button(display,"إصلاح ظهور الترجمة",this::repairDisplay).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));panel.addView(display);
  panel.addView(actions);
  LinearLayout settings=column();settings.setTag("tv-settings");settings.setVisibility(View.GONE);settings.addView(connectionPanel);connectionPanel.setVisibility(View.GONE);settings.addView(audio);
  button(settings,"عنوان ورمز يدوي — البديل السابق",()->connectionPanel.setVisibility(connectionPanel.getVisibility()==View.VISIBLE?View.GONE:View.VISIBLE));
  LinearLayout controls=actionRow();button(controls,"حجم وخلفية الترجمة",this::subtitleSettings).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));button(controls,"الإعدادات: الربط والخط والصوت",()->settings.setVisibility(settings.getVisibility()==View.VISIBLE?View.GONE:View.VISIBLE)).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));panel.addView(controls);panel.addView(settings);button(settings,"استعادة حجم وموضع الترجمة من المصدر",this::restoreCaptionControls);
  CheckBox glass=new CheckBox(this);glass.setText("واجهة زجاجية");
  glass.setChecked(getPreferences(0).getBoolean("glassPanel",true));settings.addView(glass);
  SeekBar intensity=new SeekBar(this);intensity.setContentDescription("شدة التأثير الزجاجي");intensity.setMax(100);
  intensity.setProgress(getPreferences(0).getInt("glassStrength",60));settings.addView(intensity);
  intensity.setEnabled(glass.isChecked());
  glass.setOnCheckedChangeListener((view,enabled)->{
   intensity.setEnabled(enabled);
   getPreferences(0).edit().putBoolean("glassPanel",enabled).apply();applyPanelGlass();
  });
  intensity.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){
   @Override public void onStartTrackingTouch(SeekBar bar){}
   @Override public void onStopTrackingTouch(SeekBar bar){}
   @Override public void onProgressChanged(SeekBar bar,int progress,boolean user){
    if(!user)return;
    getPreferences(0).edit().putInt("glassStrength",progress).apply();applyPanelGlass();
   }
  });
  applyPanelGlass();
  menuHandle=new Button(this);menuHandle.setText("إعدادات الترجمة ⋮");menuHandle.setTextSize(12);menuHandle.setTag("menu-handle");menuHandle.setOnClickListener(v->showPanel());menuHandle.setVisibility(View.GONE);
  FrameLayout.LayoutParams handle=new FrameLayout.LayoutParams(dp(170),dp(44),Gravity.TOP|Gravity.RIGHT);handle.setMargins(dp(12),dp(12),dp(12),dp(12));root.addView(menuHandle,handle);
  setContentView(root);root.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob)->{if(r-l!=or-ol||b-t!=ob-ot)applySubtitleStyle();});showPanel();dev.arabicgames.update.UpdateActivity.onLaunch(this,"TV");
  if(Build.VERSION.SDK_INT>=33){backCallback=()->{if(panelWindow.getVisibility()==View.VISIBLE)hidePanel();else showPanel();};getOnBackInvokedDispatcher().registerOnBackInvokedCallback(android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT,backCallback);}
  // A remembered legacy address is not fresh consent. A remembered secure mode
  // never starts plaintext discovery even though the previous host/code are retained.
  status.setText(secureMode?"الربط الآمن محفوظ كخيار. أعد الاقتران بعد إعادة تشغيل التطبيق.":"اختر الربط الآمن أو الاكتشاف القديم المؤقت للنسخ السابقة.");
  inputManager=(TvInputManager)getSystemService(TV_INPUT_SERVICE);if(inputManager!=null)inputManager.registerCallback(inputChanges,ui);
  // Start in the controllable panel. Saved HDMI selection is restored without auto-tuning.
  if(inputs.isEmpty())hdmiStatus.setText("لا توجد مداخل HDMI متاحة للتطبيق على هذه الشاشة.");
 }
 private LinearLayout actionRow(){LinearLayout row=new LinearLayout(this);row.setOrientation(LinearLayout.HORIZONTAL);row.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);return row;}
 private void showScreenCode(){
  if(!legacyConsentActive()){confirmLegacy(this::showScreenCode);return;}
  if(desktopPairing!=null)desktopPairing.close();if(pairingLock!=null&&pairingLock.isHeld())pairingLock.release();try{android.net.wifi.WifiManager wifi=(android.net.wifi.WifiManager)getApplicationContext().getSystemService(WIFI_SERVICE);if(wifi!=null){pairingLock=wifi.createMulticastLock("arabicgames-pairing");pairingLock.setReferenceCounted(false);pairingLock.acquire();}}catch(RuntimeException ignored){}String generated=Pairing.createCode();screenCode.setText("رمز الشاشة: "+generated+" · صالح 5 دقائق");
  try{desktopPairing=new DesktopPairing(generated,8789,(address,phone)->ui.post(()->{if(destroyed||!legacyConsentActive())return;screenCode.setText("✓ تم استخدام رمز الشاشة");if(pairingLock!=null&&pairingLock.isHeld())pairingLock.release();if(phone){host.setText(address);code.setText(generated);desktop.setChecked(false);connect();}else useDesktop(address);}));}
  catch(Exception e){if(pairingLock!=null&&pairingLock.isHeld())pairingLock.release();screenCode.setText("تعذر فتح اقتران الرمز؛ الاكتشاف والربط اليدوي متاحان.");}
 }
 private void discoverDesktop(){
  if(!legacyConsentActive()){confirmLegacy(this::discoverDesktop);return;}
  if(discovering||destroyed)return;int discoveryGeneration=session;discovering=true;status.setText("جارٍ البحث عن الجوال والكمبيوتر على الشبكة المحلية…");
  new Thread(()->{List<String> found;try{found=DesktopDiscovery.find();}catch(Exception e){found=Collections.emptyList();}final List<String> results=found;
   ui.post(()->{discovering=false;if(destroyed||discoveryGeneration!=session||!legacyConsentActive())return;
    if(results.isEmpty()){status.setText("لم نجد مصدرًا. شغّل الربط بالجوال أو مترجم الكمبيوتر، وتأكد من نفس الشبكة؛ العنوان اليدوي بديل.");return;}
    if(results.size()==1){useSource(results.get(0));return;}
    new AlertDialog.Builder(this).setTitle("اختر مصدر الترجمة").setItems(results.toArray(new String[0]),(d,n)->useSource(results.get(n))).setNegativeButton("إلغاء",null).show();
   });
  },"discover-desktop").start();
 }
 private int pairingAttempt;
 private void useSource(String result){if(!legacyConsentActive())return;String address=result.substring(result.indexOf(" · ")+3);if(result.startsWith("جوال"))pairPhone(address);else useDesktop(address);}
 private void pairPhone(String address){
  if(!legacyConsentActive())return;
  final int attempt=++pairingAttempt;String ticket=UUID.randomUUID().toString().replace("-","");
  status.setText("افتح تطبيق الجوال ووافق على رمز الربط: "+ticket.substring(0,6));
  new Thread(()->{for(int n=0;n<70&&!destroyed&&attempt==pairingAttempt&&legacyConsentActive();n++){
   HttpURLConnection c=null;try{
    c=(HttpURLConnection)new URL(LanEndpoint.origin(address)+"/pair?ticket="+ticket).openConnection(Proxy.NO_PROXY);c.setConnectTimeout(1500);c.setReadTimeout(1500);c.setInstanceFollowRedirects(false);c.setUseCaches(false);
    if(c.getResponseCode()!=200)break;String body;try(InputStream in=c.getInputStream()){ByteArrayOutputStream out=new ByteArrayOutputStream();byte[] b=new byte[128];int count;while((count=in.read(b))!=-1){out.write(b,0,count);if(out.size()>1024)throw new IOException();}body=out.toString("UTF-8");}
    String paired=new JSONObject(body).optString("code","");if(Pairing.validCode(paired)){ui.post(()->{if(destroyed||attempt!=pairingAttempt||!legacyConsentActive())return;host.setText(address);code.setText(paired);desktop.setChecked(false);connect();});return;}
    Thread.sleep(750);
   }catch(Exception e){break;}finally{if(c!=null)c.disconnect();}
  }ui.post(()->{if(!destroyed&&attempt==pairingAttempt&&legacyConsentActive())status.setText("لم يكتمل الربط. افتح الجوال ووافق على الرمز، ثم أعد الاكتشاف.");});},"pair-phone").start();
 }
 private void useDesktop(String address){if(!legacyConsentActive())return;host.setText(address);desktop.setChecked(true);connect();}
 private void refreshInputs(){
  inputs.clear();List<String> labels=new ArrayList<>();TvInputManager manager=(TvInputManager)getSystemService(TV_INPUT_SERVICE);
  List<TvInputInfo> list=manager==null?null:manager.getTvInputList();if(list!=null)for(TvInputInfo i:list)if(i.getType()==TvInputInfo.TYPE_HDMI&&i.isPassthroughInput()){inputs.add(i);labels.add(i.loadLabel(this).toString());}
  if(labels.isEmpty())labels.add("لا توجد مداخل HDMI");input.setAdapter(new ArrayAdapter<>(this,android.R.layout.simple_spinner_dropdown_item,labels));
  String saved=getPreferences(0).getString("hdmi","");for(int i=0;i<inputs.size();i++)if(inputs.get(i).getId().equals(saved))input.setSelection(i);
 }
 private void scheduleVideoRecovery(){
  videoAvailable=false;final int ticket=++videoTicket;
  // HDR/CEC signal transitions do not authorize a new tune. Retuning here steals the HDMI
  // active source on some Haier TVs and repeatedly stops the app. Recovery is explicit.
  ui.postDelayed(()->{if(destroyed||!resumed||ticket!=videoTicket||videoAvailable)return;
   hdmiStatus.setText("بانتظار عودة إشارة HDMI. إذا بقيت سوداء اضغط إصلاح صورة HDMI؛ لم نغيّر HDR أو نفتح تطبيق مدخل آخر.");showPanel();},6000);
 }
 private void repairVideo(){
  if(!resumed||destroyed)return;videoTicket++;videoAvailable=false;String saved=getPreferences(0).getString("hdmi","");if(saved.isEmpty())return;
  tunedInput=null;restoreHdmi=true;
  // TCL may retain an invalid video Surface across HDR/dashboard format changes.
  TvView previous=tv;FrameLayout parent=(FrameLayout)previous.getParent();previous.setCallback(null);previous.reset();parent.removeView(previous);
  tv=new TvView(this);tv.setTag("hdmi-view");tv.setFocusable(false);tv.setFocusableInTouchMode(false);tv.setDescendantFocusability(ViewGroup.FOCUS_BLOCK_DESCENDANTS);tv.setCallback(videoCallbacks);parent.addView(tv,0,new FrameLayout.LayoutParams(-1,-1));
  restoreSavedHdmi(resumeTicket);if(!videoAvailable)scheduleVideoRecovery();
 }
 private boolean tune(){
  if(inputs.isEmpty())refreshInputs();
  if(inputs.isEmpty()){hdmiStatus.setText("بانتظار تهيئة مداخل HDMI. المدخل المحفوظ لم يُحذف؛ أعد المحاولة بعد لحظات.");showPanel();return false;}
  try{int index=input.getSelectedItemPosition();if(index<0||index>=inputs.size())return false;TvInputInfo selected=inputs.get(index);if(selected.getId().equals(tunedInput))return true;
   getPreferences(0).edit().putString("hdmi",selected.getId()).putBoolean("resumeHdmi",true).apply();tunedInput=selected.getId();restoreHdmi=true;tv.tune(tunedInput,TvContract.buildChannelUriForPassthroughInput(tunedInput));restoreAudio();dev.arabicgames.update.UpdateActivity.setPlaySessionActive(true);return true;
  }catch(SecurityException e){tunedInput=null;hdmiStatus.setText("نظام الشاشة يمنع فتح HDMI من التطبيق.");}catch(Exception e){tunedInput=null;hdmiStatus.setText("تعذر فتح المدخل المختار؛ لم يُحذف المدخل المحفوظ.");}showPanel();return false;
 }
 private void inputsChanged(){if(destroyed||input==null)return;refreshInputs();if(resumed&&tunedInput==null&&getPreferences(0).getBoolean("resumeHdmi",false))restoreSavedHdmi(resumeTicket);}
 private void restoreSavedHdmi(int ticket){
  if(!resumed||destroyed||ticket!=resumeTicket||tunedInput!=null)return;refreshInputs();String saved=getPreferences(0).getString("hdmi","");if(saved.isEmpty())return;
  for(int i=0;i<inputs.size();i++)if(saved.equals(inputs.get(i).getId())){input.setSelection(i);hdmiStatus.setText("جارٍ استرجاع HDMI المحفوظ…");tune();return;}
  hdmiStatus.setText("بانتظار ظهور مدخل HDMI المحفوظ؛ لن نختار مدخلًا آخر بدلًا منه.");
 }

 private void restoreAudio(){if(tv==null||audio==null)return;if(!resumed){tv.setStreamVolume(0f);return;}if(audio.isChecked()){audioManager.requestAudioFocus(audioFocus);tv.setStreamVolume(1f);}else{tv.setStreamVolume(0f);audioManager.abandonAudioFocusRequest(audioFocus);}}
 private void stopLegacyTransport(){
  pairingAttempt++;session++;legacyAllowedUntil=0;
  if(desktopPairing!=null){desktopPairing.close();desktopPairing=null;}
  if(pairingLock!=null&&pairingLock.isHeld())pairingLock.release();
  if(pollTask!=null)pollTask.cancel(true);
  if(pollingConnection!=null)pollingConnection.disconnect();
  if(connection!=null)connection.disconnect();
  if(areaLayer!=null)areaLayer.clearAll();if(subtitle!=null)subtitle.setVisibility(View.INVISIBLE);clearCover();
 }
 private void closeSecureClient(){
  NativePinnedLanClient.Response response=secureResponse;secureResponse=null;
  NativePinnedLanClient old=secureClient;secureClient=null;
  if(old!=null||response!=null)new Thread(()->{if(old!=null)old.close();if(response!=null)response.close();},"dex-close-secure").start();
 }
 private void confirmLegacy(Runnable action){
  if(destroyed)return;
  if(legacyConsentActive()){action.run();return;}
  new AlertDialog.Builder(this).setTitle("اتصال منزلي مؤقت · غير مشفر")
   .setMessage("للنسخ القديمة فقط. قد يتمكن طرف آخر على الشبكة من قراءة الترجمة. استخدم شبكة منزلية موثوقة؛ سنوقف الاتصال بعد 30 دقيقة. لن نبدّل من الاتصال الآمن دون موافقتك.")
   .setNegativeButton("إلغاء",null).setPositiveButton("أوافق لمدة 30 دقيقة",(d,n)->{
    if(destroyed)return;stopLegacyTransport();closeSecureClient();secureMode=false;
    getPreferences(0).edit().putBoolean("secureLanV2",false).apply();
    legacyAllowedUntil=android.os.SystemClock.elapsedRealtime()+30*60*1000L;
    ui.removeCallbacks(legacyExpiry);ui.postDelayed(legacyExpiry,30*60*1000L);action.run();
   }).show();
 }
 private void showSecureEnrollment(){
  if(destroyed)return;
  final EditText entry=new EditText(this);entry.setSingleLine();entry.setTextDirection(View.TEXT_DIRECTION_LTR);
  entry.setHint("DEX2-…");entry.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
  entry.setSaveEnabled(false);entry.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
  entry.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
  LinearLayout content=column();content.setPadding(dp(16),dp(8),dp(16),dp(8));
  java.util.List<String> local=new ArrayList<>();
  try{for(java.util.Enumeration<NetworkInterface> interfaces=NetworkInterface.getNetworkInterfaces();interfaces.hasMoreElements();){
   NetworkInterface nic=interfaces.nextElement();if(!nic.isUp()||nic.isLoopback())continue;
   for(java.util.Enumeration<InetAddress> addresses=nic.getInetAddresses();addresses.hasMoreElements();){
    String ip=addresses.nextElement().getHostAddress();if(dev.arabicgames.Pairing.privateIpv4(ip)&&!local.contains(ip))local.add(ip);
   }
  }}catch(Exception ignored){}
  content.addView(label("عنوان الشاشة: "+(local.isEmpty()?"راجعه من إعدادات الشبكة":android.text.TextUtils.join(" / ",local)),14));
  content.addView(label("في Dex على الكمبيوتر اختر الربط الآمن، واستخدم عنوان الشاشة. أدخل الرمز المحلي الصالح لدقيقتين. لا ترسله لأحد؛ لن يتم حفظه.",14));content.addView(entry);
  AlertDialog dialog=new AlertDialog.Builder(this).setTitle("ربط آمن بالكمبيوتر").setView(content).setNegativeButton("إلغاء",null)
   .setPositiveButton("تحقق واربط",(d,n)->{
    String supplied=entry.getText().toString().trim();entry.getText().clear();
    NativePinnedLanClient.Ticket ticket;
    try{ticket=NativePinnedLanClient.Ticket.parse(supplied);}catch(Exception invalid){status.setText("الرمز الآمن غير صحيح؛ أنشئ رمزًا جديدًا من الكمبيوتر.");return;}
    beginSecureEnrollment(ticket);
   }).create();
  if(dialog.getWindow()!=null)dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
  dialog.setOnDismissListener(d->entry.getText().clear());dialog.show();
  if(dialog.getWindow()!=null)dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
 }
 private void beginSecureEnrollment(NativePinnedLanClient.Ticket ticket){
  if(destroyed){ticket.close();return;}
  stopLegacyTransport();closeSecureClient();secureMode=true;ui.removeCallbacks(legacyExpiry);
  final int generation=++session;acceptedRevision=0;
  getPreferences(0).edit().putBoolean("secureLanV2",true).remove("secureLanPublicPin").remove("secureLanPublicHost").apply();
  status.setText("جارٍ التحقق من هوية الكمبيوتر والربط المشفر…");
  final String publicHost=ticket.publicHost(),publicPin=ticket.publicPin();
  new Thread(()->{
   NativePinnedLanClient client;
   try{client=NativePinnedLanClient.enroll(ticket);}
   catch(Exception denied){ticket.close();post(generation,()->status.setText("تعذر الربط الآمن. تأكد من رمز الكمبيوتر وعنوان الشاشة؛ لم ننتقل للاتصال القديم."));return;}
   ui.post(()->{
    if(destroyed||!secureMode||generation!=session){client.close();return;}
    secureClient=client;
    // Public endpoint and pin only. Do not persist the one-use token or session key.
    getPreferences(0).edit().putString("secureLanPublicHost",publicHost).putString("secureLanPublicPin",publicPin).apply();
    new Thread(()->receiveSecure(client,generation),"dex-secure-sse").start();
   });
  },"dex-secure-enroll").start();
 }
 private void restartSecureReceiver(){
  NativePinnedLanClient client=secureClient;if(client==null){showSecureEnrollment();return;}
  final int generation=++session;
  NativePinnedLanClient.Response previous=secureResponse;secureResponse=null;
  if(previous!=null)new Thread(previous::close,"dex-close-old-stream").start();
  if(areaLayer!=null)areaLayer.clearAll();acceptedRevision=0;status.setText("جارٍ إعادة الاتصال بالهوية الآمنة نفسها…");
  new Thread(()->receiveSecure(client,generation),"dex-secure-reconnect").start();
 }
 private void receiveSecure(NativePinnedLanClient client,int generation){
  int failed=0,retry=300;
  while(!destroyed&&secureMode&&generation==session&&secureClient==client){
   NativePinnedLanClient.Response response=null;
   try{
    response=client.get("/v2/events");
    if(destroyed||!secureMode||generation!=session||secureClient!=client)return;
    secureResponse=response;long connectedAt=android.os.SystemClock.elapsedRealtime();
    post(generation,()->status.setText("✓ متصل اتصالًا مشفرًا — هوية الكمبيوتر مطابقة."));
    SecureSseReader reader=new SecureSseReader(response.stream());SecureSseReader.Event frame;
    while(!destroyed&&secureMode&&generation==session&&(frame=reader.next())!=null){
      if(android.os.SystemClock.elapsedRealtime()-connectedAt>=5000){failed=0;retry=300;}
      dispatchSecure(generation,frame);
    }
    if(!destroyed&&generation==session)throw new EOFException();
   }catch(NativePinnedLanClient.AuthorizationException|javax.net.ssl.SSLHandshakeException denied){
    post(generation,()->{if(secureClient==client)closeSecureClient();status.setText("انتهى الربط أو تغيّرت هوية الكمبيوتر. أعد الاقتران الآمن؛ لن نستخدم اتصالًا غير مشفر.");});return;
   }catch(Exception e){
    if(destroyed||!secureMode||generation!=session)return;
    if(++failed>=3){post(generation,()->status.setText("انقطع الاتصال الآمن. اضغط إصلاح الاتصال أو أعد الاقتران."));return;}
    post(generation,()->status.setText("إعادة اتصال مشفر بالهوية نفسها…"));
   }finally{
    if(secureResponse==response)secureResponse=null;
    if(response!=null)response.close();
   }
   if(destroyed||!secureMode||generation!=session)return;
   try{Thread.sleep(retry);}catch(InterruptedException e){Thread.currentThread().interrupt();return;}
   retry=Math.min(2500,retry*2);
  }
 }
 private void dispatchSecure(int generation,SecureSseReader.Event event){
  try{
   String name=event.name;if("ping".equals(name))return;
   JSONObject json=new JSONObject(event.data);
   if("subtitle".equals(name))post(generation,()->applyCaption(json,"بث مشفر"));
   else if("areas-clear".equals(name))post(generation,()->areaLayer.clearAll());
   else if("area".equals(name))post(generation,()->areaLayer.apply(json));
   else if("cover".equals(name))post(generation,()->showCover(json.optJSONObject("box")));
   else if("style".equals(name))post(generation,()->{remoteStyle=json;appearance=json.optJSONObject("appearance");if(appearance==null)appearance=new JSONObject();sourcePlacement="cover".equals(json.optString("placement"));captionPositionKey="";applySubtitleStyle();});
   else if("settings".equals(name))post(generation,this::showPanel);
   else if("clear".equals(name))post(generation,()->applyClear(json.optLong("revision",0)));
   // Speech playback requires a separate reviewed native audio player integration.
   // Never feed secure speech URLs into the old unencrypted receiver.
  }catch(org.json.JSONException ignored){/* invalid frame is not an HTTP fallback signal */}
 }
 private void repairConnection(){
  if(secureMode){if(secureClient==null)showSecureEnrollment();else restartSecureReceiver();return;}
  if(LanEndpoint.valid(host.getText().toString().trim())&&(desktop.isChecked()||Pairing.validCode(code.getText().toString().trim())))connect();else discoverDesktop();
 }
 private void connect(){
  if(!legacyConsentActive()){confirmLegacy(this::connect);return;}
  if(areaLayer!=null)areaLayer.clearAll();
  String address=host.getText().toString().trim(),pair=desktop.isChecked()?null:code.getText().toString().trim();
  if(!LanEndpoint.valid(address)||(pair!=null&&!Pairing.validCode(pair))){status.setText("أدخل IPv4 محليًا ورمز الجوال كاملًا.");return;}
  getPreferences(0).edit().putBoolean("secureLanV2",false).putString("host",address).putString("code",pair==null?"":pair).putBoolean("desktop",desktop.isChecked()).apply();int generation=++session;HttpURLConnection old=connection;if(old!=null)old.disconnect();status.setText(desktop.isChecked()?"جارٍ إعادة ربط الكمبيوتر المحفوظ…":"جارٍ إعادة ربط الجوال المحفوظ…");acceptedRevision=0;if(pollTask!=null)pollTask.cancel(false);if(pollingConnection!=null)pollingConnection.disconnect();
  if(pair!=null)pollTask=poller.scheduleWithFixedDelay(()->pollLatest(address,pair,generation),0,500,TimeUnit.MILLISECONDS);
  new Thread(()->receive(address,pair,generation),"phone-subtitles").start();
 }
 private void receive(String address,String pair,int generation){int retry=250,failedConnections=0;boolean searched=false;
  while(!destroyed&&generation==session&&legacyConsentActive()){HttpURLConnection conn=null;
   try{
    conn=(HttpURLConnection)new URL(LanEndpoint.origin(address)+"/events"+(pair==null?"":"?code="+pair+"&receiver="+receiverId)).openConnection(Proxy.NO_PROXY);connection=conn;conn.setConnectTimeout(4000);conn.setReadTimeout(45000);conn.setInstanceFollowRedirects(false);conn.setUseCaches(false);conn.setRequestProperty("Accept","text/event-stream");
    int result=conn.getResponseCode();if(result==403){post(generation,()->{status.setText("رمز الربط غير صحيح؛ حدّثه من إعدادات الربط.");connectionPanel.setVisibility(View.VISIBLE);});return;}
    if(result!=200)throw new IOException("HTTP "+result);retry=250;failedConnections=0;post(generation,()->{status.setText("✓ متصل. الترجمة تظهر فوق اللعبة.");connectionPanel.setVisibility(View.VISIBLE);});
    try(BufferedReader lines=new BufferedReader(new InputStreamReader(conn.getInputStream(),StandardCharsets.UTF_8))){String event="",data="",line;
     while(!destroyed&&generation==session&&legacyConsentActive()&&(line=lines.readLine())!=null){
      if(!legacyConsentActive())return;
      if(line.startsWith("event: "))event=line.substring(7);else if(line.startsWith("data: "))data=line.substring(6);else if(line.isEmpty()){
       if("subtitle".equals(event)){JSONObject json=new JSONObject(data);post(generation,()->applyCaption(json,"بث لحظي"));}
       else if("areas-clear".equals(event)){post(generation,()->areaLayer.clearAll());}
       else if("area".equals(event)){JSONObject area=new JSONObject(data);post(generation,()->areaLayer.apply(area));}
       else if("cover".equals(event)){JSONObject cover=new JSONObject(data);post(generation,()->showCover(cover.optJSONObject("box")));}
       else if("style".equals(event)){JSONObject style=new JSONObject(data);post(generation,()->{remoteStyle=style;appearance=style.optJSONObject("appearance");if(appearance==null)appearance=new JSONObject();sourcePlacement="cover".equals(style.optString("placement"));captionPositionKey="";applySubtitleStyle();});}
       else if("settings".equals(event)){post(generation,this::showPanel);}
       else if("clear".equals(event)){JSONObject json=new JSONObject(data);post(generation,()->applyClear(json.optLong("revision",0)));}event="";data="";
      }
     }
    }
    if(!destroyed&&generation==session)throw new EOFException("Relay closed");
   }catch(Exception e){if(legacyConsentActive()&&pair==null&&!searched&&++failedConnections>=3){searched=true;post(generation,()->{if(legacyConsentActive())discoverDesktop();});}String reason=e instanceof SocketTimeoutException?"مهلة استقبال":e instanceof EOFException?"الجوال أغلق الاتصال":e instanceof ConnectException?"خدمة الجوال غير متاحة":e.getClass().getSimpleName();int count=++drops;post(generation,()->status.setText("إعادة ربط ("+count+"): "+reason));}
   finally{if(conn!=null)conn.disconnect();}if(destroyed||generation!=session||!legacyConsentActive())return;try{Thread.sleep(retry);}catch(InterruptedException e){return;}retry=Math.min(2500,retry*2);
  }
 }
 private void pollLatest(String address,String pair,int generation){
  if(destroyed||session!=generation||!legacyConsentActive())return;HttpURLConnection c=null;
  try{c=(HttpURLConnection)new URL(LanEndpoint.origin(address)+"/latest?code="+pair+"&receiver="+receiverId).openConnection(Proxy.NO_PROXY);pollingConnection=c;c.setConnectTimeout(1800);c.setReadTimeout(1800);c.setInstanceFollowRedirects(false);c.setUseCaches(false);if(c.getResponseCode()!=200)return;
   StringBuilder body=new StringBuilder();try(BufferedReader r=new BufferedReader(new InputStreamReader(c.getInputStream(),StandardCharsets.UTF_8))){String line;while((line=r.readLine())!=null){body.append(line);if(body.length()>2000000)return;}}
   JSONObject json=new JSONObject(body.toString());if(!legacyConsentActive())return;post(generation,()->{if(!legacyConsentActive())return;JSONObject style=json.optJSONObject("style");if(style!=null){remoteStyle=style;appearance=style.optJSONObject("appearance");if(appearance==null)appearance=new JSONObject();applySubtitleStyle();}org.json.JSONArray areas=json.optJSONArray("areas");if(areas!=null)for(int i=0;i<areas.length();i++){JSONObject area=areas.optJSONObject(i);if(area!=null)areaLayer.apply(area);}if(json.optBoolean("active"))applyCaption(json,"استقبال احتياطي");else applyClear(json.optLong("revision",0));});
  }catch(Exception ignored){}finally{if(c!=null)c.disconnect();}
 }
 private void positionCustomCaption(JSONObject box){currentCaptionBox=box;customCaption=true;layoutCaption();}
 private void applyCaption(JSONObject json,String route){
  String text=json.optString("text","");long rev=json.optLong("revision",0);if(text.isEmpty()||rev>0&&rev<acceptedRevision)return;if(rev>0&&rev==acceptedRevision&&text.equals(lastArabic))return;
  acceptedRevision=Math.max(acceptedRevision,rev);manualTestUntil=0;currentLineHeight=json.optDouble("lineHeight",Double.NaN);applySubtitleStyle();if(!text.equals(lastArabic)){subtitleCount++;lastArabic=text;}if(json.optBoolean("customPlacement",false))positionCustomCaption(json.optJSONObject("box"));else positionCaption(json.optJSONObject("box"));String receipt="آخر ترجمة: "+text+"\nسطور: "+subtitleCount+" · "+route;if(!android.text.TextUtils.equals(received.getText(),receipt))received.setText(receipt);show(text,Math.max(250,Math.min(10000,json.optInt("duration",5000))));
 }
 private void positionCaption(JSONObject box){currentCaptionBox=box;customCaption=false;layoutCaption();}
 private void layoutCaption(){
  View parent=(View)subtitle.getParent();if(parent==null)return;int w=parent.getWidth(),h=parent.getHeight();if(w<1||h<1)return;
  JSONObject box=currentCaptionBox;double l=box==null?.1:box.optDouble("left",.1),t=box==null?.78:box.optDouble("top",.78),r=box==null?.9:box.optDouble("right",.9),b=box==null?.92:box.optDouble("bottom",.92);
  if(!Double.isFinite(l)||!Double.isFinite(t)||!Double.isFinite(r)||!Double.isFinite(b)||l<0||t<0||r>1||b>1||r<=l||b<=t)return;
  int available=Math.max(dp(60),(int)((r-l)*w));String desiredPosition=appearance.optString("position","custom");boolean minimum="cover".equals(desiredPosition)&&appearance.optBoolean("coverMinimum",true);
  int minWidth=minimum?available:0,minHeight=minimum?(int)((b-t)*h):0;if(subtitle.getMinWidth()!=minWidth)subtitle.setMinWidth(minWidth);if(subtitle.getMinHeight()!=minHeight)subtitle.setMinHeight(minHeight);subtitle.setMaxWidth(available);subtitle.setMaxHeight(Math.max((int)Math.ceil(subtitle.getTextSize()*1.4f)+subtitle.getPaddingTop()+subtitle.getPaddingBottom(),(int)(h*("custom".equals(desiredPosition)||"cover".equals(desiredPosition)?b-t:.4))));
  subtitle.measure(View.MeasureSpec.makeMeasureSpec(available,View.MeasureSpec.AT_MOST),View.MeasureSpec.makeMeasureSpec((int)(h*.4),View.MeasureSpec.AT_MOST));
  int sw=subtitle.getMeasuredWidth(),sh=subtitle.getMeasuredHeight();String horizontal=appearance.optString("align","center"),vertical=appearance.optString("vertical","bottom");
  float x=(float)(l*w)+("left".equals(horizontal)?0:"right".equals(horizontal)?available-sw:(available-sw)/2f);
  String position=appearance.optString("position",customCaption?"custom":sourcePlacement?"cover":"custom");float y;
  if("above".equals(position))y=(float)(t*h)-sh-dp(4);else if("below".equals(position))y=(float)(b*h)+dp(4);else if("cover".equals(position))y=(float)((t+b)*h/2)-sh/2f;
  else y=(float)(t*h)+("top".equals(vertical)?0:"center".equals(vertical)?(float)((b-t)*h-sh)/2:(float)((b-t)*h)-sh);
  if(getPreferences(0).getBoolean("localCaptionPosition",false))y=h-sh-h*getPreferences(0).getInt("subtitleBottom",7)/100f;
  FrameLayout.LayoutParams p=new FrameLayout.LayoutParams(-2,-2,Gravity.TOP|Gravity.LEFT);p.leftMargin=Math.round(Math.max(0,Math.min(w-sw,x)));p.topMargin=Math.round(Math.max(0,Math.min(h-sh,y)));FrameLayout.LayoutParams old=(FrameLayout.LayoutParams)subtitle.getLayoutParams();if(old.width!=p.width||old.height!=p.height||old.leftMargin!=p.leftMargin||old.topMargin!=p.topMargin||old.gravity!=p.gravity)subtitle.setLayoutParams(p);
 }
 private void clearCover(){if(earlyCover!=null){((android.view.ViewGroup)earlyCover.getParent()).removeView(earlyCover);earlyCover=null;}}
 private void showCover(JSONObject b){if(b==null)return;clearCover();FrameLayout root=(FrameLayout)subtitle.getParent();double l=b.optDouble("left",-1),t=b.optDouble("top",-1),r=b.optDouble("right",-1),bottom=b.optDouble("bottom",-1);if(l<0||t<0||r>1||bottom>1||r<=l||bottom<=t)return;View mask=new View(this);mask.setBackgroundColor(Color.BLACK);FrameLayout.LayoutParams p=new FrameLayout.LayoutParams((int)((r-l)*root.getWidth()),(int)((bottom-t)*root.getHeight()),Gravity.TOP|Gravity.LEFT);p.leftMargin=(int)(l*root.getWidth());p.topMargin=(int)(t*root.getHeight());root.addView(mask,p);earlyCover=mask;panelWindow.bringToFront();ui.postDelayed(()->{if(earlyCover==mask)clearCover();},5000);}
 private void applyClear(long revision){if(revision>0&&revision<acceptedRevision)return;acceptedRevision=Math.max(acceptedRevision,revision);if(SystemClock.uptimeMillis()<manualTestUntil)return;lastArabic="";clearCover();ui.removeCallbacks(hide);hide.run();}
 private void testLocal(String text){manualTestUntil=SystemClock.uptimeMillis()+7000;show(text,7000);}
 private void post(int generation,Runnable action){ui.post(()->{if(!destroyed&&session==generation)action.run();});}
 private void show(String text,int ms){clearCover();if(!android.text.TextUtils.equals(subtitle.getText(),text)){subtitle.setText(CaptionVisual.speaker(text,appearance));int fade=Math.max(0,Math.min(300,appearance.optInt("fadeMs",100)));subtitle.animate().cancel();if(fade>0){subtitle.setAlpha(0);subtitle.animate().alpha(1).setDuration(fade).start();}else subtitle.setAlpha(1);}layoutCaption();if(subtitle.getVisibility()!=View.VISIBLE)subtitle.setVisibility(View.VISIBLE);ui.removeCallbacks(hide);ui.postDelayed(hide,ms);}
 static float captionPixels(int configured,int width,int height,double lineHeight,boolean match){
  float base=Math.max(4,Math.min(144,configured))*Math.max(1,width)/1920f,size=base;
  if(match&&Double.isFinite(lineHeight)&&lineHeight>0&&lineHeight<.2)size=Math.max(Math.min(24,base*.75f),Math.min(base,(float)(lineHeight*height*1.1)));
  return Math.max(4,Math.min(160,size));
 }
 private void applySubtitleStyle(){
  boolean local=getPreferences(0).getBoolean("localCaptionStyle",false);View parent=(View)subtitle.getParent();int width=parent!=null&&parent.getWidth()>0?parent.getWidth():getResources().getDisplayMetrics().widthPixels,height=parent!=null&&parent.getHeight()>0?parent.getHeight():getResources().getDisplayMetrics().heightPixels;
  android.content.SharedPreferences prefs=getPreferences(0);
  int opacity=local?prefs.getInt("subtitleOpacity",70):remoteStyle.optInt("background",72);
  boolean sizeOverride=local||prefs.contains("remoteFontOverride");
  int configured=sizeOverride?prefs.getInt("remoteFontOverride",prefs.getInt("subtitleSize",32)):remoteStyle.optInt("fontSize",32);
  float size=sizeOverride?Math.max(4,Math.max(8,Math.min(144,configured))*width/1920f):captionPixels(configured,width,height,currentLineHeight,appearance.optBoolean("matchSize",true));
  // Auto-size and WRAP_CONTENT feed the previous small measured width back into the next size.
  // Disable it before setTextSize, since Android ignores explicit sizes while auto-size is enabled.
  subtitle.setAutoSizeTextTypeWithDefaults(TextView.AUTO_SIZE_TEXT_TYPE_NONE);CaptionVisual.apply(subtitle,appearance,opacity,size);if(getPreferences(0).getBoolean("localCaptionLineSpacing",false))subtitle.setLineSpacing(0,Math.max(60,Math.min(200,getPreferences(0).getInt("subtitleLineSpacing",112)))/100f);layoutCaption();
 }
 private void subtitleSettings(){
  LinearLayout content=column();content.setPadding(dp(20),dp(10),dp(20),dp(10));boolean local=getPreferences(0).getBoolean("localCaptionStyle",false);
  TextView sizeLabel=label("",15),opacityLabel=label("",15);content.addView(sizeLabel);
  View picture=(View)subtitle.getParent();int pictureWidth=picture!=null&&picture.getWidth()>0?picture.getWidth():getResources().getDisplayMetrics().widthPixels;int initialFont=getPreferences(0).contains("remoteFontOverride")?getPreferences(0).getInt("remoteFontOverride",32):local?getPreferences(0).getInt("subtitleSize",20):Math.round(subtitle.getTextSize()*1920f/Math.max(1,pictureWidth));SeekBar size=new SeekBar(this);size.setTag("subtitle-size");size.setMax(136);size.setKeyProgressIncrement(1);size.setLayoutDirection(View.LAYOUT_DIRECTION_LTR);size.setProgress(Math.max(0,Math.min(136,initialFont-8)));content.addView(size);stepButtons(content,size,"subtitle-size","حجم الخط");
  TextView spacingLabel=label("",15);content.addView(spacingLabel);SeekBar spacing=new SeekBar(this);spacing.setTag("subtitle-line-spacing");spacing.setMax(140);spacing.setKeyProgressIncrement(1);spacing.setLayoutDirection(View.LAYOUT_DIRECTION_LTR);spacing.setProgress((getPreferences(0).getBoolean("localCaptionLineSpacing",false)?Math.max(60,Math.min(200,getPreferences(0).getInt("subtitleLineSpacing",112))):112)-60);content.addView(spacing);stepButtons(content,spacing,"subtitle-line-spacing","تباعد الأسطر");
  Spinner placement=new Spinner(this);placement.setAdapter(new ArrayAdapter<>(this,android.R.layout.simple_spinner_dropdown_item,new String[]{"تلقائي — القوائم قرب النص والحوار بالأسفل","الحوار دائمًا في الأسفل","الترجمة عند موضع النص المقروء"}));placement.setSelection(getPreferences(0).getInt("captionPlacement",0));placement.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){public void onNothingSelected(android.widget.AdapterView<?> parent){}public void onItemSelected(android.widget.AdapterView<?> parent,View view,int selected,long id){getPreferences(0).edit().putInt("captionPlacement",selected).apply();}});content.addView(placement);
  content.addView(opacityLabel);SeekBar opacity=new SeekBar(this);opacity.setMax(100);opacity.setKeyProgressIncrement(1);opacity.setProgress(Math.max(0,Math.min(100,local?getPreferences(0).getInt("subtitleOpacity",70):remoteStyle.optInt("background",72))));content.addView(opacity);
  TextView positionLabel=label("",15);content.addView(positionLabel);SeekBar position=new SeekBar(this);position.setTag("subtitle-position");position.setMax(33);position.setKeyProgressIncrement(1);position.setProgress(Math.max(0,Math.min(33,getPreferences(0).getInt("subtitleBottom",7)-2)));content.addView(position);
  Runnable labels=()->{positionLabel.setText("ارتفاع الترجمة من الأسفل: "+(position.getProgress()+2)+"%");sizeLabel.setText("حجم الخط: "+(size.getProgress()+8));opacityLabel.setText("خلفية الترجمة: "+opacity.getProgress()+"%");spacingLabel.setText("تباعد الأسطر: "+(spacing.getProgress()+60)+"%");};
  SeekBar.OnSeekBarChangeListener styleListener=new SeekBar.OnSeekBarChangeListener(){public void onStartTrackingTouch(SeekBar bar){}public void onStopTrackingTouch(SeekBar bar){}public void onProgressChanged(SeekBar bar,int progress,boolean user){getPreferences(0).edit().remove("remoteFontOverride").putBoolean("localCaptionStyle",true).putInt("subtitleSize",size.getProgress()+8).putInt("subtitleOpacity",opacity.getProgress()).apply();labels.run();applySubtitleStyle();}};
  size.setOnSeekBarChangeListener(styleListener);opacity.setOnSeekBarChangeListener(styleListener);spacing.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){public void onStartTrackingTouch(SeekBar bar){}public void onStopTrackingTouch(SeekBar bar){}public void onProgressChanged(SeekBar bar,int progress,boolean user){getPreferences(0).edit().putBoolean("localCaptionLineSpacing",true).putInt("subtitleLineSpacing",spacing.getProgress()+60).apply();labels.run();applySubtitleStyle();}});
  position.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){public void onStartTrackingTouch(SeekBar bar){}public void onStopTrackingTouch(SeekBar bar){}public void onProgressChanged(SeekBar bar,int progress,boolean user){getPreferences(0).edit().putBoolean("localCaptionPosition",true).putInt("subtitleBottom",position.getProgress()+2).apply();labels.run();layoutCaption();}});labels.run();
  ScrollView form=new ScrollView(this);form.addView(content);new android.app.AlertDialog.Builder(this).setTitle("حجم وخلفية الترجمة").setView(form).setPositiveButton("تم",(d,w)->{}).setNeutralButton("اتباع تنسيق الجهاز المرسل",(d,w)->{restoreCaptionControls();}).show();
  testLocal("آرثر: معاينة حجم الترجمة العربية.");
 }
 private void stepButtons(LinearLayout content,SeekBar bar,String tag,String name){LinearLayout row=actionRow();row.setLayoutDirection(View.LAYOUT_DIRECTION_LTR);Button minus=button(row,"−",()->bar.setProgress(Math.max(0,bar.getProgress()-1))),plus=button(row,"+",()->bar.setProgress(Math.min(bar.getMax(),bar.getProgress()+1)));minus.setTag(tag+"-minus");plus.setTag(tag+"-plus");minus.setContentDescription("تقليل "+name+" درجة واحدة");plus.setContentDescription("زيادة "+name+" درجة واحدة");minus.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));plus.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));content.addView(row);}
 private void repairDisplay(){
  getPreferences(0).edit().putInt("subtitleSize",20).putInt("subtitleOpacity",70).putInt("subtitleBottom",7).apply();
  applySubtitleStyle();subtitle.bringToFront();panelWindow.bringToFront();
  testLocal("اختبار الإصلاح — الترجمة العربية تظهر هنا");
  repairConnection();
 }
 private void applyPanelGlass(){
  PanelGlass.apply(panel,panelGlow,getPreferences(0).getBoolean("glassPanel",true),
      getPreferences(0).getInt("glassStrength",60));
 }
 private void hidePanel(){panelWindow.setVisibility(View.GONE);panelGlow.setVisibility(View.GONE);menuHandle.setVisibility(View.GONE);View root=(View)panelWindow.getParent();root.setFocusableInTouchMode(true);root.setDefaultFocusHighlightEnabled(false);root.requestFocus();}
 private void showPanel(){panelGlow.setVisibility(View.VISIBLE);panelWindow.setVisibility(View.VISIBLE);panelWindow.bringToFront();if(menuHandle!=null)menuHandle.setVisibility(View.GONE);panelWindow.setDescendantFocusability(ViewGroup.FOCUS_AFTER_DESCENDANTS);View primary=panel.findViewWithTag(secureMode?"secure-lan-primary":"discover-primary");if(primary!=null&&primary.getVisibility()==View.VISIBLE){primary.requestFocus();return;}for(int n=0;n<panel.getChildCount();n++){View v=panel.getChildAt(n);if(v instanceof Button&&v.getVisibility()==View.VISIBLE){v.requestFocus();break;}}}
 private void restoreCaptionControls(){
  getPreferences(0).edit().putBoolean("localCaptionStyle",false).putBoolean("localCaptionPosition",false)
      .putBoolean("localCaptionLineSpacing",false).remove("remoteFontOverride").remove("subtitleSize")
      .remove("subtitleBottom").apply();
  applySubtitleStyle();
 }
 private boolean adjustCaption(int key){
  android.content.SharedPreferences prefs=getPreferences(0);
  if(key==KeyEvent.KEYCODE_DPAD_UP||key==KeyEvent.KEYCODE_DPAD_DOWN){
   int bottom=prefs.getInt("subtitleBottom",7);
   View picture=(View)subtitle.getParent();
   if(!prefs.getBoolean("localCaptionPosition",false)&&picture!=null&&picture.getHeight()>0){
    FrameLayout.LayoutParams lp=(FrameLayout.LayoutParams)subtitle.getLayoutParams();
    bottom=Math.round(100f*(picture.getHeight()-lp.topMargin-subtitle.getMeasuredHeight())/picture.getHeight());
   }
   bottom=Math.max(0,Math.min(90,bottom+(key==KeyEvent.KEYCODE_DPAD_UP?1:-1)));
   prefs.edit().putBoolean("localCaptionPosition",true).putInt("subtitleBottom",bottom).apply();
   layoutCaption();
   return true;
  }
  if(key==KeyEvent.KEYCODE_DPAD_RIGHT||key==KeyEvent.KEYCODE_DPAD_LEFT){
   View picture=(View)subtitle.getParent();
   int pixels=picture!=null&&picture.getWidth()>0?picture.getWidth():getResources().getDisplayMetrics().widthPixels;
   int size=prefs.getInt("remoteFontOverride",Math.round(subtitle.getTextSize()*1920f/Math.max(1,pixels)));
   prefs.edit().putInt("remoteFontOverride",Math.max(8,Math.min(144,size+(key==KeyEvent.KEYCODE_DPAD_RIGHT?2:-2)))).apply();
   applySubtitleStyle();
   return true;
  }
  return false;
 }
 @Override public boolean dispatchKeyEvent(KeyEvent event){
  int key=event.getKeyCode();if(key==swallowedKey){
   if(event.getAction()==KeyEvent.ACTION_UP)swallowedKey=-1;
   else if(event.getAction()==KeyEvent.ACTION_DOWN&&panelWindow!=null&&panelWindow.getVisibility()!=View.VISIBLE)
    adjustCaption(key);
   return true;
  }
  boolean hidden=panelWindow!=null&&panelWindow.getVisibility()!=View.VISIBLE;
  boolean shortcut=key==KeyEvent.KEYCODE_BACK||key==KeyEvent.KEYCODE_MENU||key==KeyEvent.KEYCODE_INFO||key==KeyEvent.KEYCODE_PROG_RED||key==KeyEvent.KEYCODE_PROG_GREEN||key==KeyEvent.KEYCODE_PROG_BLUE||hidden&&(key>=KeyEvent.KEYCODE_0&&key<=KeyEvent.KEYCODE_4)||hidden&&(key==KeyEvent.KEYCODE_DPAD_CENTER||key==KeyEvent.KEYCODE_ENTER||key==KeyEvent.KEYCODE_DPAD_UP||key==KeyEvent.KEYCODE_DPAD_DOWN||key==KeyEvent.KEYCODE_DPAD_LEFT||key==KeyEvent.KEYCODE_DPAD_RIGHT);
  if(shortcut){if(event.getAction()==KeyEvent.ACTION_DOWN){swallowedKey=key;if(event.getRepeatCount()==0)onKeyDown(key,event);}return true;}
  return super.dispatchKeyEvent(event);
 }
 @Override public boolean onKeyDown(int key,KeyEvent event){
  if(key==KeyEvent.KEYCODE_PROG_GREEN){if(panelWindow.getVisibility()==View.VISIBLE)hidePanel();else showPanel();return true;}
  if(key==KeyEvent.KEYCODE_PROG_BLUE){testLocal("جيسون: هذه معاينة شكل الترجمة. افتح الباب، لوسيا.");return true;}
  if(panelWindow.getVisibility()!=View.VISIBLE&&key>=KeyEvent.KEYCODE_1&&key<=KeyEvent.KEYCODE_4){int index=key-KeyEvent.KEYCODE_1;if(index<inputs.size()){input.setSelection(index);tune();}return true;}
  if(panelWindow.getVisibility()!=View.VISIBLE&&key==KeyEvent.KEYCODE_0){discoverDesktop();return true;}
  if(panelWindow.getVisibility()!=View.VISIBLE&&adjustCaption(key))return true;

  if(key==KeyEvent.KEYCODE_PROG_RED){testLocal("اختبار العربية — الحروف متصلة؟");return true;}
  if(key==KeyEvent.KEYCODE_BACK||key==KeyEvent.KEYCODE_MENU){if(panelWindow.getVisibility()==View.VISIBLE)hidePanel();else showPanel();return true;}
  if(key==KeyEvent.KEYCODE_INFO){showPanel();return true;}
  if(panelWindow.getVisibility()!=View.VISIBLE&&(key==KeyEvent.KEYCODE_DPAD_CENTER||key==KeyEvent.KEYCODE_ENTER||key==KeyEvent.KEYCODE_DPAD_UP||key==KeyEvent.KEYCODE_DPAD_DOWN||key==KeyEvent.KEYCODE_DPAD_LEFT||key==KeyEvent.KEYCODE_DPAD_RIGHT)){showPanel();return true;}
  return super.onKeyDown(key,event);
 }
 @Override public void onBackPressed(){if(panelWindow.getVisibility()==View.VISIBLE)hidePanel();else showPanel();}
 @Override protected void onResume(){super.onResume();resumed=true;if(!secureMode&&legacyAllowedUntil!=0&&!legacyConsentActive())legacyExpiry.run();final int ticket=++resumeTicket;if(input!=null)refreshInputs();
  if(tunedInput==null&&(restoreHdmi||getPreferences(0).getBoolean("resumeHdmi",false))){showPanel();for(long delay:new long[]{100,400,1000,2000,4000})ui.postDelayed(()->restoreSavedHdmi(ticket),delay);}else if(tv!=null&&audio!=null){restoreAudio();if(!videoAvailable&&restoreHdmi)scheduleVideoRecovery();}
 }
 @Override protected void onPause(){resumed=false;resumeTicket++;super.onPause();}
 private void releaseHdmiSession(){videoTicket++;videoAvailable=false;if(tunedInput!=null){restoreHdmi=true;getPreferences(0).edit().putBoolean("resumeHdmi",true).apply();tunedInput=null;if(tv!=null)tv.reset();}dev.arabicgames.update.UpdateActivity.setPlaySessionActive(false);}
 @Override protected void onStop(){videoTicket++;if(tv!=null)tv.setStreamVolume(0f);if(audioManager!=null&&audioFocus!=null)audioManager.abandonAudioFocusRequest(audioFocus);super.onStop();}
 @Override public void onDestroy(){if(desktopPairing!=null)desktopPairing.close();if(pairingLock!=null&&pairingLock.isHeld())pairingLock.release();if(inputManager!=null)inputManager.unregisterCallback(inputChanges);dev.arabicgames.update.UpdateActivity.setPlaySessionActive(false);destroyed=true;closeSecureClient();ui.removeCallbacks(legacyExpiry);if(areaLayer!=null)areaLayer.clearAll();if(Build.VERSION.SDK_INT>=33&&backCallback!=null)getOnBackInvokedDispatcher().unregisterOnBackInvokedCallback(backCallback);pairingAttempt++;if(pollTask!=null)pollTask.cancel(true);poller.shutdownNow();if(pollingConnection!=null)pollingConnection.disconnect();session++;if(connection!=null)connection.disconnect();ui.removeCallbacksAndMessages(null);tv.reset();if(audioManager!=null)audioManager.abandonAudioFocusRequest(audioFocus);super.onDestroy();}
 private int dp(int n){return Math.round(n*getResources().getDisplayMetrics().density);}
 private TextView label(String text,int size){TextView v=new TextView(this);v.setText(text);v.setTextColor(Color.WHITE);v.setTextSize(size);v.setPadding(0,dp(3),0,dp(3));return v;}
 private LinearLayout column(){LinearLayout v=new LinearLayout(this);v.setOrientation(LinearLayout.VERTICAL);v.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);return v;}
 private Button button(LinearLayout parent,String text,Runnable action){Button b=new Button(this);b.setText(text);b.setTextSize(13);b.setAllCaps(false);b.setMinHeight(dp(44));b.setPadding(dp(10),dp(6),dp(10),dp(6));
  android.graphics.drawable.StateListDrawable colors=new android.graphics.drawable.StateListDrawable();
  GradientDrawable focused=new GradientDrawable();focused.setColor(0xff72e2b1);focused.setCornerRadius(dp(10));
  GradientDrawable normal=new GradientDrawable();normal.setColor(0xff34465f);normal.setCornerRadius(dp(10));
  colors.addState(new int[]{android.R.attr.state_focused},focused);colors.addState(new int[]{},normal);b.setBackground(colors);
  b.setTextColor(new android.content.res.ColorStateList(new int[][]{new int[]{android.R.attr.state_focused},new int[]{}},new int[]{0xff0f1724,0xfff4f7fa}));
  b.setOnClickListener(v->action.run());LinearLayout.LayoutParams layout=new LinearLayout.LayoutParams(-1,-2);layout.topMargin=dp(6);parent.addView(b,layout);return b;}
 private final class PanelScroll extends ScrollView {PanelScroll(Context c){super(c);}@Override protected void onMeasure(int w,int h){super.onMeasure(w,View.MeasureSpec.makeMeasureSpec((int)(getResources().getDisplayMetrics().heightPixels*.90),View.MeasureSpec.AT_MOST));}}
}
