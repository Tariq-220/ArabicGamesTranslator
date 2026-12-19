// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.update;
import android.app.*;import android.content.*;import android.content.pm.*;import android.os.*;import android.view.*;import android.widget.*;
import org.json.*;import java.io.*;import java.net.*;import java.nio.charset.StandardCharsets;import java.security.MessageDigest;import java.util.*;import java.util.concurrent.*;import java.util.regex.*;

/** Same-package, same-signature APK updates from this repository's release assets only. */
public final class UpdateActivity extends Activity {
 static final String REPOSITORY="Tariq-220/ArabicGamesTranslator", API="https://api.github.com/repos/"+REPOSITORY+"/releases?per_page=20";
 private static volatile boolean playSession;
 public static void setPlaySessionActive(boolean active){playSession=active;}
 private static final ExecutorService WORK=Executors.newSingleThreadExecutor();private static volatile boolean working;private static volatile String message="";private static volatile File prepared;private static volatile String preparedRestore;
 private final Handler ui=new Handler(Looper.getMainLooper());private TextView status;private String flavor;
 static final class Asset {final String name,url,digest,version,restores;final long size;Asset(String n,String u,String h,String v,String restore,long s){name=n;url=u;digest=h;version=v;restores=restore;size=s;}}
 static int compare(String a,String b){String[] x=a.split("\\."),y=b.split("\\.");for(int i=0;i<3;i++){int d=Integer.compare(Integer.parseInt(x[i]),Integer.parseInt(y[i]));if(d!=0)return d;}return 0;}
 static Asset choose(JSONArray releases,String flavor,String current)throws Exception {
  return choose(releases,flavor,current,false);
 }
 static Asset choose(JSONArray releases,String flavor,String current,boolean restore)throws Exception {
  boolean preview=flavor.endsWith("Preview");
  String platform=preview?flavor.substring(0,flavor.length()-7):flavor;
  if(!platform.equals("Phone")&&!platform.equals("TV"))throw new IOException("Invalid platform");
  String suffix=(preview?"-Preview":"")+(platform.equals("Phone")?"-arm64":"");
  String versionPattern="(\\d+\\.\\d+\\.\\d+)";
  Pattern pattern=Pattern.compile("^"+(preview?"Dex-":"ArabicGames-")+platform+"-"+versionPattern+(restore?"-Restore-"+versionPattern:"")+suffix+"\\.apk$");Asset newest=null;
  for(int i=0;i<releases.length();i++){JSONObject release=releases.getJSONObject(i);if(release.optBoolean("draft")||release.optBoolean("prerelease")!=preview)continue;String tag=release.getString("tag_name");if(!tag.matches("[a-zA-Z0-9._-]{1,80}"))continue;
   JSONArray assets=release.getJSONArray("assets");for(int j=0;j<assets.length();j++){JSONObject a=assets.getJSONObject(j);String name=a.getString("name");Matcher m=pattern.matcher(name);if(!m.matches())continue;String version=m.group(1),restored=restore?m.group(2):null;if(compare(version,current)<=0||restore&&compare(restored,current)>=0||newest!=null&&compare(version,newest.version)<=0)continue;
    String digest=a.optString("digest"),url=a.getString("browser_download_url");long size=a.getLong("size");if(!digest.matches("sha256:[0-9a-fA-F]{64}")||size<1||size>250_000_000||!url.equals("https://github.com/"+REPOSITORY+"/releases/download/"+tag+"/"+name))throw new IOException("بيانات تحديث غير موثوقة.");newest=new Asset(name,url,digest.substring(7).toLowerCase(Locale.ROOT),version,restored,size);
  }}return newest;
 }
 private static boolean allowed(URL u){return u.getProtocol().equals("https")&&(u.getPort()==-1||u.getPort()==443)&&u.getUserInfo()==null&&Arrays.asList("api.github.com","github.com","release-assets.githubusercontent.com","objects.githubusercontent.com").contains(u.getHost());}
 private static HttpURLConnection connect(String address)throws Exception {URL u=new URL(address);for(int r=0;r<6;r++){if(!allowed(u))throw new IOException("مصدر تحديث غير مسموح.");HttpURLConnection c=(HttpURLConnection)u.openConnection();c.setInstanceFollowRedirects(false);c.setConnectTimeout(15000);c.setReadTimeout(30000);c.setRequestProperty("User-Agent","ArabicGames-Updater/1");c.setRequestProperty("Accept-Encoding","identity");int status=c.getResponseCode();if(status>=300&&status<400){String next=c.getHeaderField("Location");c.disconnect();if(next==null)throw new IOException("Invalid redirect");u=new URL(u,next);continue;}if(status!=200){c.disconnect();throw new IOException("HTTP "+status);}return c;}throw new IOException("Too many redirects");}
 static String platformFlavor(String packageName){
  boolean preview=packageName.endsWith(".preview");
  String base=preview?packageName.substring(0,packageName.length()-8):packageName;
  return (base.endsWith(".tv")?"TV":"Phone")+(preview?"Preview":"");
 }
 private static Asset check(Context c,String flavor,boolean restore)throws Exception {HttpURLConnection connection=connect(API);try(InputStream in=connection.getInputStream();ByteArrayOutputStream out=new ByteArrayOutputStream()){byte[] b=new byte[8192];int n;while((n=in.read(b))!=-1){if(out.size()+n>2_000_000)throw new IOException("بيانات إصدار كبيرة.");out.write(b,0,n);}return choose(new JSONArray(out.toString("UTF-8")),flavor,c.getPackageManager().getPackageInfo(c.getPackageName(),0).versionName,restore);}finally{connection.disconnect();}}
 private static String hash(byte[] bytes){StringBuilder s=new StringBuilder();for(byte b:bytes)s.append(String.format(Locale.ROOT,"%02x",b&255));return s.toString();}
 static void verifyPackage(Context c,File apk)throws Exception {verifyPackage(c,apk,null);}
 private static void verifyPackage(Context c,File apk,String expectedVersion)throws Exception {
  PackageManager pm=c.getPackageManager();int flags=Build.VERSION.SDK_INT>=28?PackageManager.GET_SIGNING_CERTIFICATES:PackageManager.GET_SIGNATURES;
  PackageInfo next=pm.getPackageArchiveInfo(apk.getAbsolutePath(),flags),current=pm.getPackageInfo(c.getPackageName(),flags);
  if(next==null||!next.packageName.equals(c.getPackageName())||(Build.VERSION.SDK_INT>=28?next.getLongVersionCode()<=current.getLongVersionCode():next.versionCode<=current.versionCode))throw new IOException("التحديث لا يطابق التطبيق أو ليس أحدث.");
  if(expectedVersion!=null&&!expectedVersion.equals(next.versionName))throw new IOException("رقم الإصدار داخل الحزمة غير مطابق.");
  Signature[] before=Build.VERSION.SDK_INT>=28?current.signingInfo.getApkContentsSigners():current.signatures,after=Build.VERSION.SDK_INT>=28?next.signingInfo.getApkContentsSigners():next.signatures;
  if(before==null||after==null||before.length!=after.length||before.length==0)throw new IOException("توقيع تحديث غير مطابق.");Set<String> existing=new HashSet<>();for(Signature s:before)existing.add(hash(MessageDigest.getInstance("SHA-256").digest(s.toByteArray())));for(Signature s:after)if(!existing.remove(hash(MessageDigest.getInstance("SHA-256").digest(s.toByteArray()))))throw new IOException("توقيع تحديث غير مطابق.");
 }
 private static File download(Context c,Asset asset,boolean background)throws Exception {
  File folder=new File(c.getCacheDir(),"updates");if(!folder.isDirectory()&&!folder.mkdirs())throw new IOException("تعذر إنشاء مجلد التحديث.");File part=new File(folder,"update.part"),apk=new File(folder,asset.name);if(folder.getUsableSpace()<asset.size+20_000_000)throw new IOException("المساحة لا تكفي للتحديث.");HttpURLConnection connection=connect(asset.url);
  try {MessageDigest digest=MessageDigest.getInstance("SHA-256");try(InputStream in=connection.getInputStream();OutputStream out=new FileOutputStream(part)){byte[] b=new byte[65536];long count=0;int n;while((n=in.read(b))!=-1){if(background&&playSession)throw new InterruptedIOException("التنزيل مؤجل حتى تنتهي جلسة اللعب.");count+=n;if(count>asset.size)throw new IOException("حجم التحديث غير مطابق.");out.write(b,0,n);digest.update(b,0,n);message="تنزيل "+asset.version+" · "+(count*100/asset.size)+"٪";}if(count!=asset.size||!hash(digest.digest()).equals(asset.digest))throw new IOException("فشل التحقق من التحديث.");}
   verifyPackage(c,part,asset.version);java.nio.file.Files.move(part.toPath(),apk.toPath(),java.nio.file.StandardCopyOption.REPLACE_EXISTING);return apk;
  }finally{connection.disconnect();part.delete();}
 }
 public static void onLaunch(Activity activity,String flavor){Context app=activity.getApplicationContext();android.content.SharedPreferences prefs=app.getSharedPreferences("updates",0);if(playSession||!prefs.getBoolean("automatic",true)||System.currentTimeMillis()-prefs.getLong("checked",0)<12*60*60*1000L||working)return;
  working=true;WORK.execute(()->{try{Asset asset=check(app,platformFlavor(app.getPackageName()),false);prefs.edit().putLong("checked",System.currentTimeMillis()).apply();if(asset!=null&&!playSession){prepared=download(app,asset,true);preparedRestore=null;message="التحديث "+asset.version+" جاهز للتثبيت من صفحة التحديثات.";activity.runOnUiThread(()->{if(!activity.isFinishing()&&!activity.isDestroyed())new AlertDialog.Builder(activity).setTitle("تحديث جاهز").setMessage(message).setPositiveButton("فتح التحديث",(d,w)->activity.startActivity(new Intent(activity,UpdateActivity.class))).setNegativeButton("لاحقًا",null).show();});}}catch(Exception e){message="تعذر فحص التحديث؛ حاول من صفحة التحديثات.";}finally{working=false;}});
 }
 private static final int UP_BG=0xff0b1524,UP_SURFACE=0xff142434,UP_EDGE=0xff294253,UP_MINT=0xff87f8d7,UP_TEXT=0xfff4f7fa,UP_MUTED=0xffb4c8d7;
 private Button checkButton,installButton,restoreButton;
 private TextView installHint;
 private final Runnable refresh=new Runnable(){public void run(){renderUpdateState();ui.postDelayed(this,600);}};
 private void renderUpdateState(){
  String value=message;
  if(value.isEmpty())value=working?"جارٍ الفحص…":"لم يُفحص التحديث في هذه الجلسة.";
  if(!value.contentEquals(status.getText()))status.setText(value);
  int color=value.startsWith("تعذر")||value.startsWith("فشل")?0xffffbdaf:working?0xffffd99b:UP_MUTED;
  if(status.getCurrentTextColor()!=color)status.setTextColor(color);
  File apk=prepared;
  boolean available=apk!=null&&apk.isFile();
  checkButton.setEnabled(!working);
  restoreButton.setEnabled(!working);
  installButton.setEnabled(available&&!working&&!playSession);
  String action=available&&preparedRestore!=null?"تثبيت حزمة الاستعادة":"تثبيت الحزمة المحفوظة";
  if(!action.contentEquals(installButton.getText()))installButton.setText(action);
  String hint=playSession?"أنه جلسة اللعب قبل التثبيت.":available?"التثبيت يطلب موافقتك في نافذة أندرويد.":"يظهر خيار التثبيت بعد تنزيل حزمة موثوقة.";
  if(!hint.contentEquals(installHint.getText()))installHint.setText(hint);
 }
 @Override public void onCreate(Bundle saved){
  super.onCreate(saved);flavor=platformFlavor(getPackageName());
  getWindow().setStatusBarColor(UP_BG);getWindow().setNavigationBarColor(UP_BG);
  LinearLayout root=new LinearLayout(this);root.setOrientation(LinearLayout.VERTICAL);root.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);
  root.setPadding(dp(18),dp(16),dp(18),dp(20));root.setBackgroundColor(UP_BG);
  text(root,"التحديثات",12).setTextColor(UP_MUTED);
  TextView title=text(root,"تحديث التطبيق",24);title.setTypeface(null,android.graphics.Typeface.BOLD);
  LinearLayout session=section(root,"التحديث العادي");
  String current="غير معروف";
  try{current=getPackageManager().getPackageInfo(getPackageName(),0).versionName;}catch(PackageManager.NameNotFoundException ignored){}
  text(session,"الإصدار المثبّت: "+current+" · "+(flavor.endsWith("Preview")?"تجريبي":"مستقر"),14).setTextColor(UP_MINT);
  status=text(session,"",14);status.setTag("update-state");
  checkButton=button(session,"فحص وتنزيل أحدث تحديث",true,()->{if(working)return;working=true;message="فحص الإصدارات…";Context app=getApplicationContext();WORK.execute(()->{try{Asset asset=check(app,flavor,false);if(asset==null)message="نسختك محدثة؛ لا يوجد إصدار أحدث لجهازك.";else{prepared=download(app,asset,false);preparedRestore=null;message="تم تنزيل "+asset.version+" والتحقق منه. اضغط تثبيت التحديث.";}}catch(Exception e){message=e instanceof IOException?"تعذر التحديث: "+e.getMessage():"تعذر فحص التحديث. أعد المحاولة لاحقًا.";}finally{working=false;}});});
  installButton=button(session,"تثبيت الحزمة المحفوظة",false,this::install);
  installHint=text(session,"",12);installHint.setTextColor(UP_MUTED);
  LinearLayout settings=section(root,"الإعدادات");
  CheckBox auto=new CheckBox(this);auto.setText("فحص وتنزيل التحديث تلقائيًا");auto.setTextColor(UP_TEXT);auto.setButtonTintList(new android.content.res.ColorStateList(new int[][]{new int[]{android.R.attr.state_checked},new int[]{}},new int[]{UP_MINT,UP_MUTED}));
  auto.setChecked(getSharedPreferences("updates",0).getBoolean("automatic",true));
  auto.setOnCheckedChangeListener((v,on)->getSharedPreferences("updates",0).edit().putBoolean("automatic",on).apply());settings.addView(auto);
  text(settings,"يفحص Dex البصمة والتوقيع قبل التثبيت.",12).setTextColor(UP_MUTED);
  LinearLayout extras=section(root,"الاستعادة والإصدارات الأخرى");
  restoreButton=button(extras,"البحث عن نسخة استعادة متوافقة",false,this::checkRestore);
  text(extras,"للرجوع إلى سلوك إصدار سابق، وليس لتحديث التطبيق العادي.",12).setTextColor(UP_MUTED);
  button(extras,"كل الإصدارات والملفات المنفصلة ↗",false,()->{try{startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse("https://github.com/"+REPOSITORY+"/releases")));}catch(ActivityNotFoundException e){message="لا يوجد متصفح؛ افتح صفحة مستودعنا من جهاز آخر.";}});
  button(root,"رجوع",false,this::finish);
  ScrollView scroll=new ScrollView(this);scroll.setFillViewport(true);scroll.setBackgroundColor(UP_BG);scroll.addView(root);
  if(Build.VERSION.SDK_INT>=30){
   scroll.setOnApplyWindowInsetsListener((view,insets)->{android.graphics.Insets bars=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout());view.setPadding(bars.left,bars.top,bars.right,bars.bottom);return insets;});
  }else scroll.setFitsSystemWindows(true);
  setContentView(scroll);renderUpdateState();
 }
 private void checkRestore(){
  if(working)return;
  if(playSession){message="أنه جلسة اللعب قبل تنزيل حزمة الاستعادة.";return;}
  working=true;message="جارٍ فحص حزم الاستعادة…";
  Context app=getApplicationContext();
  WORK.execute(()->{
   try{
    Asset asset=check(app,flavor,true);
    if(asset==null){message="لا توجد حزمة استعادة متوافقة مع إصدار جهازك.";return;}
    prepared=download(app,asset,true);
    preparedRestore=asset.restores;
    message="حزمة استعادة سلوك "+asset.restores+" جاهزة. اضغط تثبيت الحزمة المحفوظة.";
   }catch(Exception error){message="تعذر تنزيل حزمة استعادة موثوقة.";}
   finally{working=false;}
  });
 }
 private int dp(int n){return Math.round(getResources().getDisplayMetrics().density*n);}
 private android.graphics.drawable.GradientDrawable fill(int color,int edge,int radius){
  android.graphics.drawable.GradientDrawable d=new android.graphics.drawable.GradientDrawable();
  d.setColor(color);d.setCornerRadius(dp(radius));if(edge!=0)d.setStroke(Math.max(1,dp(1)),edge);return d;
 }
 private LinearLayout section(LinearLayout root,String value){
  LinearLayout box=new LinearLayout(this);box.setOrientation(LinearLayout.VERTICAL);box.setPadding(dp(12),dp(9),dp(12),dp(10));box.setBackground(fill(UP_SURFACE,UP_EDGE,16));
  LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=dp(10);root.addView(box,p);
  text(box,value,16).setTypeface(null,android.graphics.Typeface.BOLD);return box;
 }
 private TextView text(LinearLayout root,String value,int size){
  TextView view=new TextView(this);view.setText(value);view.setTextColor(UP_TEXT);view.setTextSize(size);view.setPadding(dp(4),dp(3),dp(4),dp(4));root.addView(view);return view;
 }
 private Button button(LinearLayout root,String label,boolean primary,Runnable task){
  Button b=new Button(this);b.setAllCaps(false);b.setText(label);b.setTextSize(14);b.setMinHeight(dp(48));
  b.setTextColor(new android.content.res.ColorStateList(new int[][]{new int[]{-android.R.attr.state_enabled},new int[]{}},new int[]{0xff8fa7b9,primary?0xffcef5e8:UP_TEXT}));
  android.graphics.drawable.StateListDrawable states=new android.graphics.drawable.StateListDrawable();
  states.addState(new int[]{-android.R.attr.state_enabled},fill(UP_SURFACE,UP_EDGE,14));
  states.addState(new int[]{android.R.attr.state_focused},fill(0xff244b4b,UP_MINT,14));
  states.addState(new int[]{},fill(primary?0xff1b3e43:0xff172b3b,primary?0xff417569:UP_EDGE,14));
  b.setBackground(new android.graphics.drawable.RippleDrawable(android.content.res.ColorStateList.valueOf(0x456baaaa),states,null));
  b.setOnClickListener(v->task.run());LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=dp(6);root.addView(b,p);return b;
 }
 private void install(){
  if(working||playSession){message="أنه جلسة اللعب أو التنزيل قبل التثبيت.";return;}
  String restores=preparedRestore;
  if(restores!=null){
   new AlertDialog.Builder(this).setTitle("استعادة إصدار سابق")
       .setMessage("ستُستعاد وظائف الإصدار "+restores+" مع الاحتفاظ ببيانات التطبيق. تابع فقط إذا كنت تريد الرجوع.")
       .setPositiveButton("استعادة",(dialog,which)->installPrepared()).setNegativeButton("إلغاء",null).show();
   return;
  }
  installPrepared();
 }
 private void installPrepared(){if(working||playSession)return;File apk=prepared;if(apk==null||!apk.isFile()){message="اضغط فحص وتنزيل التحديث أولًا.";return;}if(!getPackageManager().canRequestPackageInstalls()){try{startActivity(new Intent(android.provider.Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,android.net.Uri.parse("package:"+getPackageName())));message="اسمح لهذا التطبيق بتثبيت تحديثه ثم ارجع واضغط تثبيت.";}catch(ActivityNotFoundException e){message="اسمح بتثبيت التطبيقات من إعدادات التلفزيون أو الجوال.";}return;}
  try{verifyPackage(this,apk);PackageInstaller installer=getPackageManager().getPackageInstaller();PackageInstaller.SessionParams params=new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);params.setAppPackageName(getPackageName());int id=installer.createSession(params);
   try(PackageInstaller.Session session=installer.openSession(id)){try(InputStream in=new FileInputStream(apk);OutputStream out=session.openWrite("base.apk",0,apk.length())){byte[] b=new byte[65536];int n;while((n=in.read(b))!=-1)out.write(b,0,n);session.fsync(out);}Intent callback=new Intent(this,InstallResultActivity.class);PendingIntent pending=PendingIntent.getActivity(this,id,callback,PendingIntent.FLAG_UPDATE_CURRENT|(Build.VERSION.SDK_INT>=31?PendingIntent.FLAG_MUTABLE:0));session.commit(pending.getIntentSender());}message="انتظر نافذة أندرويد ووافق على تحديث التطبيق.";
  }catch(Exception e){message="تعذر تثبيت التحديث؛ لم تتغير النسخة الحالية.";}}
 @Override protected void onResume(){super.onResume();ui.post(refresh);}
 @Override protected void onPause(){ui.removeCallbacks(refresh);super.onPause();}
}
