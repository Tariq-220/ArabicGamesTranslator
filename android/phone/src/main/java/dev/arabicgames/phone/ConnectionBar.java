// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.*;import android.os.*;import android.widget.*;
/** Fixed outside page scrolling; reports connection separately from translation. */
final class ConnectionBar extends LinearLayout {
 private final TextView state;private final Handler ui=new Handler(Looper.getMainLooper());
 ConnectionBar(Context c){super(c);setTag("session-status");setOrientation(HORIZONTAL);setGravity(android.view.Gravity.CENTER_VERTICAL);setBackgroundColor(Ui.BG);setPadding(Ui.dp(c,10),Ui.dp(c,4),Ui.dp(c,10),Ui.dp(c,4));state=Ui.text(c,"",12);addView(state,new LinearLayout.LayoutParams(0,-2,1));
  android.widget.Button test=Ui.button(c,this,"اختبار العربية\nعلى الشاشة",false,()->{if(!CaptureService.screenTest())c.startForegroundService(new Intent(c,CaptureService.class).setAction("test"));android.widget.Toast.makeText(c,"اختبار الربط فقط؛ ابدأ الترجمة لقراءة اللعبة",android.widget.Toast.LENGTH_LONG).show();});test.setLayoutParams(new LinearLayout.LayoutParams(Ui.dp(c,140),-2));
 }
 private final Runnable refresh=new Runnable(){public void run(){Context c=getContext();String provider=AiPreferences.provider(c);String model=AiPreferences.NATIVE.equals(provider)?(LocalModels.installed(c,LocalModels.selected(c))?"محفوظ على الجهاز":"يحتاج تنزيلًا"):AiPreferences.cloud(c)?"سحابي — يُفحص عند الطلب":Status.modelReady?"جاهز":"لم يُجهّز";
  boolean source=Status.running||Status.captureActive,configured=AiPreferences.NATIVE.equals(provider)?LocalModels.installed(c,LocalModels.selected(c)):AiPreferences.cloud(c)||Status.modelReady;boolean ready=source?CaptureService.engineReady():configured,complete=source&&ready&&Status.clients>0;setBackground(Ui.background(c,complete?0xff174b35:0xff193041));state.setText("① المصدر: "+(source?"يعمل":"افتح البث")+" · ② المحرك: "+(ready?"جاهز":"يحتاج إعدادًا")+"\n③ الشاشة: "+(Status.clients>0?"متصلة ("+Status.clients+")":"غير متصلة")+" · "+(Status.arabic.isEmpty()?"بانتظار الترجمة":"الترجمة تعمل"));ui.postDelayed(this,700);}};
 @Override protected void onAttachedToWindow(){super.onAttachedToWindow();ui.post(refresh);}
 @Override protected void onDetachedFromWindow(){ui.removeCallbacks(refresh);super.onDetachedFromWindow();}
 static LinearLayout dock(Context c,android.view.View page){LinearLayout box=Ui.column(c);box.addView(new ConnectionBar(c));box.addView(page,new LinearLayout.LayoutParams(-1,0,1));return box;}
}
