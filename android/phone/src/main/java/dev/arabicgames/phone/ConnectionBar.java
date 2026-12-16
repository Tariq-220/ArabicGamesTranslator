// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.*;import android.os.*;import android.widget.*;
/** Fixed outside page scrolling; reports connection separately from translation. */
final class ConnectionBar extends LinearLayout {
 private int lastColor;private final TextView state;private final Handler ui=new Handler(Looper.getMainLooper());
 ConnectionBar(Context c){super(c);setTag("session-status");setOrientation(HORIZONTAL);setGravity(android.view.Gravity.CENTER_VERTICAL);setBackgroundColor(Ui.BG);setPadding(Ui.dp(c,10),Ui.dp(c,4),Ui.dp(c,10),Ui.dp(c,4));state=Ui.text(c,"",12);addView(state,new LinearLayout.LayoutParams(0,-2,1));
  state.setMaxLines(2);
  state.setEllipsize(android.text.TextUtils.TruncateAt.END);
  setContentDescription("حالة المصدر والمحرك والشاشة. اضغط لاختبار الشاشة");
  setOnClickListener(view->{
   if(!CaptureService.screenTest())c.startForegroundService(new Intent(c,CaptureService.class).setAction("test"));
  });
 }
 private final Runnable refresh=new Runnable(){public void run(){Context c=getContext();String provider=AiPreferences.provider(c);  boolean source=CaptureService.receivingFrames(),configured=AiPreferences.memoryOnly(c)||(AiPreferences.NATIVE.equals(provider)?LocalModels.installed(c,LocalModels.selected(c)):AiPreferences.cloud(c)||Status.modelReady);boolean ready=source?CaptureService.engineReady():configured,complete=source&&ready&&Status.clients>0;int color=complete?0xff174b35:!ready?0xff673054:Status.clients==0?0xff614710:0xff193f60;if(color!=lastColor){lastColor=color;setBackground(Ui.background(c,color));}String message="البث "+(source?"يعمل":"بانتظار الصورة")+"  ·  المحرك "+(ready?"جاهز":"يحتاج إعدادًا")+"  ·  الشاشة "+(Status.clients>0?"متصلة":"غير متصلة");if(source)message+="\nالقراءة: "+(SystemClock.elapsedRealtime()-Status.cardActivityAt<2200&&!Status.cardActivity.isEmpty()?Status.cardActivity:"الحوار");if(!message.contentEquals(state.getText()))state.setText(message);ui.postDelayed(this,700);}};
 @Override protected void onAttachedToWindow(){super.onAttachedToWindow();ui.post(refresh);}
 @Override protected void onDetachedFromWindow(){ui.removeCallbacks(refresh);super.onDetachedFromWindow();}
 static LinearLayout dock(Context c,android.view.View page){LinearLayout box=Ui.column(c);box.addView(new ConnectionBar(c));box.addView(page,new LinearLayout.LayoutParams(-1,0,1));return box;}
}
