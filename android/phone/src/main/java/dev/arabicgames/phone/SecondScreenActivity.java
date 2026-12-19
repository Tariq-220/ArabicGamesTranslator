// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.*;
import android.graphics.Bitmap;
import android.os.*;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import java.io.IOException;
import java.net.DatagramSocket;
import android.widget.*;
import com.google.zxing.*;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.qrcode.QRCodeWriter;
public final class SecondScreenActivity extends Activity {
 private final Handler ui=new Handler(Looper.getMainLooper());private TextView link;private ImageView qr;private String current="";private String target;private TextView repairState;private boolean repairing;
 private String requestedCode;
 private final Runnable update=new Runnable(){public void run(){
  RelayServer relay=RelayServer.active;
  if(qr==null)return;
  String url=relay==null?"":"http://"+Status.address()+":"+relay.getListeningPort()+"/screen?code="+Status.code;
  if(url.isEmpty()&&!current.isEmpty()){current="";qr.setImageDrawable(null);link.setText("بانتظار خدمة الربط…");}
  if(!url.isEmpty()&&!Status.code.isEmpty()&&!Status.addresses().isEmpty()&&!url.equals(current)){current=url;link.setText(url);try{BitMatrix bits=new QRCodeWriter().encode(url,BarcodeFormat.QR_CODE,420,420);Bitmap bitmap=Bitmap.createBitmap(420,420,Bitmap.Config.RGB_565);for(int y=0;y<420;y++)for(int x=0;x<420;x++)bitmap.setPixel(x,y,bits.get(x,y)?0xff000000:0xffffffff);qr.setImageBitmap(bitmap);}catch(Exception e){link.setText("تعذر إنشاء QR؛ انسخ الرابط بعد تشغيل مصدر الترجمة.");}}
  ui.postDelayed(this,700);
 }};
 static Intent intent(Activity activity,String target){
  return new Intent(activity,SecondScreenActivity.class).putExtra("display-target",target);
 }
 @Override public void onCreate(Bundle state){
  super.onCreate(state);
  show(state==null?getIntent().getStringExtra("display-target"):state.getString("target"));
 }
 @Override protected void onSaveInstanceState(Bundle state){
  state.putString("target",target);
  super.onSaveInstanceState(state);
 }
 private void show(String selected){
  target=selected;
  if(!"tv".equals(selected))requestedCode=null;
  qr=null;current="";
  LinearLayout root=PhoneSetup.page(this,"الشاشة",selected==null?"أين تعرض الترجمة؟":switch(selected){
   case "tv"->"ربط التلفزيون";
   case "web"->"ربط المتصفح";
   case "pc"->"العرض من الكمبيوتر";
   default->"العرض على الجوال";
  },true);
  if(selected==null){
   PhoneSetup.choice(this,root,"Android TV أو Google TV","اقتران برمز الشاشة",()->choose("tv"));
   PhoneSetup.choice(this,root,"شاشة عبر المتصفح","الرابط ورمز QR",()->choose("web"));
   PhoneSetup.choice(this,root,"شاشة الجوال","عرض الترجمة فوق اللعبة",()->choose("phone"));
   return;
  }
  if("tv".equals(selected)){
   LinearLayout pairing=SecondaryUi.card(this,root,null);
   pairing.addView(Ui.text(this,"افتح Dex على التلفزيون واختر «عرض رمز الشاشة». وصّل الجهازين بالشبكة نفسها.",15));
   SecondaryUi.button(this,pairing,"إدخال الرمز والاقتران",true,this::pairScreen);
   pairing.addView(new ConnectionBar(this,true,true));
   LinearLayout fallback=SecondaryUi.fold(this,root,"مساعدة الربط والطرق البديلة");
   SecondaryUi.button(this,fallback,"إصلاح الاتصال",false,this::repair);
   SecondaryUi.button(this,fallback,"عرض عنوان الجوال ورمزه",false,this::showManualPairing);
   repairState=Ui.text(this,"",14);fallback.addView(repairState);
   installTv(this,fallback);
   enableRelay();
  }else if("web".equals(selected)){
   LinearLayout web=SecondaryUi.card(this,root,null);
   web.addView(Ui.text(this,"امسح الرمز من الجهاز الآخر وهو على الشبكة نفسها.",15));
   qr=new ImageView(this);qr.setContentDescription("رمز QR لشاشة الترجمة");
   web.addView(qr,new LinearLayout.LayoutParams(-1,Ui.dp(this,220)));
   link=Ui.text(this,"بانتظار خدمة الربط…",14);link.setTextIsSelectable(true);link.setTextDirection(android.view.View.TEXT_DIRECTION_LTR);web.addView(link);
   SecondaryUi.button(this,web,"نسخ الرابط",true,()->{if(!current.isEmpty())getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("شاشة Dex",current));});
   enableRelay();ui.removeCallbacks(update);ui.post(update);
  }else{
   root.addView(Ui.text(this,"pc".equals(selected)?"شغّل الترجمة في Dex على Windows. على التلفزيون اختر اكتشاف الكمبيوتر ثم اختر جهازك.":"ستظهر الترجمة فوق اللعبة في الجوال.",15));
   if("phone".equals(selected))SecondaryUi.button(this,root,"فتح اللعبة",true,()->SourcePathsActivity.launch(this,SourcePathsActivity.selected(this)));
  }
  SecondaryUi.button(this,root,"تغيير طريقة العرض",false,()->show(null));
 }
 static final String TV_APK="https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/tv-v0.4.19-preview/Dex-TV-0.4.19-Preview.apk";
 static void installTv(Activity activity,LinearLayout parent){
  if(!activity.getPackageName().endsWith(".preview")){
   parent.addView(Ui.text(activity,"افتح Dex على Android TV أو Google TV. من أيقونة التحديثات افحص الإصدار الرسمي قبل الاقتران.",14));
   return;
  }
  parent.addView(Ui.text(activity,"على Android TV أو Google TV افتح Downloader، ثم الصق رابط ملف Dex وثبّته.",14));
  Ui.button(activity,parent,"نسخ رابط APK للتلفزيون",false,()->{
   activity.getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("Dex TV",TV_APK));
   Toast.makeText(activity,"نُسخ رابط APK",Toast.LENGTH_SHORT).show();
  });
  Ui.button(activity,parent,"فتح رابط تحميل Dex TV",false,()->{
   try{activity.startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse(TV_APK)));}
   catch(ActivityNotFoundException ignored){Toast.makeText(activity,"انسخ الرابط وافتحه عبر Downloader على التلفزيون",Toast.LENGTH_LONG).show();}
  });
 }
 private void choose(String selected){
  getSharedPreferences("reading",0).edit().putString("displayTarget",selected)
   .putBoolean("showCaptions",selected.equals("phone")).apply();
  show(selected);
 }
 private void enableRelay(){startForegroundService(new Intent(this,CaptureService.class).setAction("relay"));}
 private void showManualPairing(){
  RelayServer relay=RelayServer.active;
  String host=Status.address();
  if(relay==null||!dev.arabicgames.Pairing.privateIpv4(host)||!dev.arabicgames.Pairing.validCode(Status.code)){
   enableRelay();
   repairState.setText("بانتظار عنوان الجوال. اتصل بالشبكة المحلية وأعد فتح الخيار.");
   return;
  }
  String endpoint=host+":"+relay.getListeningPort();
  new AlertDialog.Builder(this).setTitle("ربط التلفزيون بعنوان الجوال")
      .setMessage("على التلفزيون افتح «الإعدادات: الربط والخط والصوت» ثم «عنوان ورمز يدوي». اختر الجوال وأدخل:\n\nالعنوان  "+endpoint+"\nالرمز  "+Status.code)
      .setPositiveButton("تم",null).show();
 }
 private void pairScreen(){
  EditText input=new EditText(this);
  input.setInputType(android.text.InputType.TYPE_CLASS_NUMBER);input.setHint("12345678");
  input.setTextDirection(android.view.View.TEXT_DIRECTION_LTR);
  input.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(8)});
  new AlertDialog.Builder(this).setTitle("أدخل الرمز الظاهر في تطبيق الشاشة").setView(input)
      .setNegativeButton("إلغاء",null).setPositiveButton("اقتران",(d,w)->{
   try{requestConnection(dev.arabicgames.TvCodeClient.normalize(input.getText().toString()));}
   catch(IllegalArgumentException error){Toast.makeText(this,error.getMessage(),Toast.LENGTH_LONG).show();}
  }).show();
 }
 private void repair(){
  if(RelayServer.active!=null&&RelayServer.active.hasStreamingScreen()){
   CaptureService.screenTest();repairState.setText("الشاشة متصلة؛ أُرسل اختبار الترجمة");return;
  }
  pairScreen();
 }
 private void requestConnection(String code){
  if(repairing){
   requestedCode=code;
   repairState.setText("سيبدأ الاقتران بالرمز المحدد بعد انتهاء المحاولة الحالية…");
   return;
  }
  connect(code);
 }
 private void connect(String code){
  if(repairing||isFinishing()||isDestroyed())return;
  RelayServer relay=RelayServer.active;
  if(relay==null){
   enableRelay();
   if(repairState!=null)repairState.setText("خدمة الربط تبدأ؛ أعد المحاولة بعد ظهور حالة الشاشة");
   return;
  }
  repairing=true;
  if(repairState!=null)repairState.setText("جارٍ البحث عن الشاشة…");
  new Thread(()->{
   java.util.Set<String> attempted=new java.util.HashSet<>();
   String message;
   try(DatagramSocket socket=pairingSocket()){
    String ip=dev.arabicgames.TvCodeClient.pair(code,relay.getListeningPort(),candidate->{
     attempted.add(candidate);relay.stageScreen(candidate,code);
    },socket,relay.onlyLinkedScreenAddress());
    relay.confirmScreen(ip,code);
    message="تم ربط الشاشة";
   }catch(Exception error){
    message=vpnActive()?"تعذر الوصول للشاشة محليًا أثناء تشغيل VPN. تحقق من السماح بالشبكة المحلية، أو جرّب عنوان الجوال ورمزه على الشاشة."
        :"تعذر الربط؛ افتح Dex على التلفزيون وتحقق من الشبكة أو أدخل رمز الشاشة الجديد";
   }finally{for(String ip:attempted)relay.unstageScreen(ip);}
   String result=message;
   ui.post(()->{
    repairing=false;
    if(isFinishing()||isDestroyed()||repairState==null||!"tv".equals(target))return;
    String next=requestedCode;
    requestedCode=null;
    if(next!=null&&!next.equals(code))connect(next);
    else repairState.setText(result);
   });
  },"tv-code-client").start();
 }
 private boolean vpnActive(){
  ConnectivityManager manager=getSystemService(ConnectivityManager.class);
  if(manager==null)return false;
  Network active=manager.getActiveNetwork();
  NetworkCapabilities capabilities=active==null?null:manager.getNetworkCapabilities(active);
  return capabilities!=null&&capabilities.hasTransport(NetworkCapabilities.TRANSPORT_VPN);
 }
 private DatagramSocket pairingSocket()throws IOException{
  DatagramSocket socket=new DatagramSocket();
  ConnectivityManager manager=getSystemService(ConnectivityManager.class);
  if(manager==null||!vpnActive())return socket;
  try{
   for(Network network:manager.getAllNetworks()){
    NetworkCapabilities capabilities=manager.getNetworkCapabilities(network);
    if(capabilities==null||capabilities.hasTransport(NetworkCapabilities.TRANSPORT_VPN)||
       !capabilities.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)&&!capabilities.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET))continue;
    android.net.LinkProperties links=manager.getLinkProperties(network);
    if(links==null||links.getLinkAddresses().stream().noneMatch(link->
       link.getAddress() instanceof java.net.Inet4Address&&dev.arabicgames.Pairing.privateIpv4(link.getAddress().getHostAddress())))continue;
    // Bind only discovery for the user's local screen. Android can reject the bind for a VPN in lockdown mode.
    network.bindSocket(socket);
    return socket;
   }
   return socket;
  }catch(IOException|SecurityException denied){
   socket.close();
   return new DatagramSocket();
  }
 }
 @Override protected void onResume(){super.onResume();ui.removeCallbacks(update);ui.post(update);}
 @Override protected void onPause(){ui.removeCallbacks(update);super.onPause();}
}
