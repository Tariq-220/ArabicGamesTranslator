// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.*;
import android.graphics.Bitmap;
import android.os.*;
import android.widget.*;
import com.google.zxing.*;
import com.google.zxing.common.BitMatrix;
import com.google.zxing.qrcode.QRCodeWriter;
public final class SecondScreenActivity extends Activity {
 private final Handler ui=new Handler(Looper.getMainLooper());private TextView link;private ImageView qr;private String current="";
 private final Runnable update=new Runnable(){public void run(){String url="http://"+Status.address()+":8787/screen?code="+Status.code;
  if(!Status.code.isEmpty()&&!Status.addresses().isEmpty()&&!url.equals(current)){current=url;link.setText(url);try{BitMatrix bits=new QRCodeWriter().encode(url,BarcodeFormat.QR_CODE,420,420);Bitmap bitmap=Bitmap.createBitmap(420,420,Bitmap.Config.RGB_565);for(int y=0;y<420;y++)for(int x=0;x<420;x++)bitmap.setPixel(x,y,bits.get(x,y)?0xff000000:0xffffffff);qr.setImageBitmap(bitmap);}catch(Exception e){link.setText("تعذر إنشاء QR؛ انسخ الرابط بعد تشغيل مصدر الترجمة.");}}
  ui.postDelayed(this,700);
 }};
 @Override public void onCreate(Bundle state){LiveTools.theme(this);super.onCreate(state);LinearLayout root=Ui.column(this);root.setBackgroundColor(Ui.BG);root.setPadding(20,20,20,20);
  root.addView(Ui.text(this,"العرض على الشاشة",24));root.addView(Ui.text(this,"وصّل الشاشة بنفس الشبكة أو بنقطة اتصال الجوال. من تطبيق الشاشة اختر اكتشاف الجوال، ثم وافق على الرمز هنا أو أثناء البث. للبث في المتصفح امسح QR. لا تشارك الرابط خارج شبكتك.",14));
  root.addView(new ConnectionBar(this));
  Ui.button(this,root,"إدخال رمز الشاشة والاقتران",true,this::pairScreen);

  Ui.button(this,root,"عنوان الربط ورمزه",false,()->new AlertDialog.Builder(this).setTitle("الربط اليدوي بالشاشة").setMessage("العناوين المحلية: "+String.join(" / ",Status.addresses())+"\nالمنفذ: 8787\nالرمز: "+Status.code+"\nإذا كان VPN يمنع الشبكة المحلية، اسمح للتطبيق بالاتصال المحلي في إعدادات VPN.").setPositiveButton("إغلاق",null).show());
  Ui.button(this,root,"فتح خيارات الترجمة على الشاشة المتصلة",false,()->{RelayServer relay=RelayServer.active;if(relay!=null)relay.openTvPanel();});
  startForegroundService(new Intent(this,CaptureService.class).setAction("relay"));
  qr=new ImageView(this);root.addView(qr,new LinearLayout.LayoutParams(-1,Ui.dp(this,260)));link=Ui.text(this,"بانتظار تشغيل مصدر الترجمة…",15);link.setTextIsSelectable(true);link.setTextDirection(android.view.View.TEXT_DIRECTION_LTR);root.addView(link);
  Ui.button(this,root,"نسخ رابط الشاشة الثانية",false,()->{if(!current.isEmpty())((android.content.ClipboardManager)getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("شاشة الترجمة",current));});Ui.button(this,root,"رجوع",false,this::finish);
  ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);
 }
 private void pairScreen(){EditText input=new EditText(this);input.setInputType(android.text.InputType.TYPE_CLASS_NUMBER);input.setHint("12345678");input.setTextDirection(android.view.View.TEXT_DIRECTION_LTR);input.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(8)});new AlertDialog.Builder(this).setTitle("أدخل الرمز الظاهر في تطبيق الشاشة").setMessage("من الشاشة اختر عرض رمز الشاشة. يجب أن يكون الجهازان على الشبكة نفسها.").setView(input).setNegativeButton("إلغاء",null).setPositiveButton("اقتران",(d,w)->{final String value;try{value=dev.arabicgames.TvCodeClient.normalize(input.getText().toString());}catch(IllegalArgumentException e){Toast.makeText(this,e.getMessage(),Toast.LENGTH_LONG).show();return;}RelayServer relay=RelayServer.active;if(relay==null){Toast.makeText(this,"انتظر تشغيل خدمة الربط ثم أعد المحاولة",Toast.LENGTH_LONG).show();return;}link.setText("جارٍ الاقتران…");new Thread(()->{java.util.Set<String> attempted=new java.util.HashSet<>();String matched=null;try{matched=dev.arabicgames.TvCodeClient.pair(value,relay.getListeningPort(),ip->{attempted.add(ip);relay.linkScreen(ip,value);});final String ip=matched;relay.confirmScreen(ip);ui.post(()->{if(!isDestroyed())Toast.makeText(this,"تم اقتران الشاشة: "+ip,Toast.LENGTH_LONG).show();});}catch(Exception e){ui.post(()->{if(!isDestroyed())Toast.makeText(this,"تعذر الاقتران؛ تحقق من الرمز والشبكة. طرق الربط السابقة متاحة.",Toast.LENGTH_LONG).show();});}finally{for(String ip:attempted)if(!ip.equals(matched))relay.unlinkScreen(ip);}},"tv-code-client").start();}).show();}
 @Override protected void onResume(){super.onResume();ui.post(update);}
 @Override protected void onPause(){ui.removeCallbacks(update);super.onPause();}
}
