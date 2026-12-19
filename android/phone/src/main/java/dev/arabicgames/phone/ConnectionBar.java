// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.content.DialogInterface;
import android.view.View;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Gravity;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Fixed session health strip, shared by Home and the live player. */
final class ConnectionBar extends LinearLayout {
 private static final String[] LABELS={"البث","المحرك","الشاشة","الترجمة"};
 private final TextView[] cards = new TextView[LABELS.length];
 private final Handler ui=new Handler(Looper.getMainLooper());
 private SessionHealth.Snapshot shown;
 private AlertDialog details;
 private String lastDetails;
 private final boolean scheduled,integrated;

 ConnectionBar(Context c){this(c,true,false);}
 ConnectionBar(Context c,boolean scheduled,boolean integrated){
  super(c);this.scheduled=scheduled;this.integrated=integrated;
  setTag("session-status");
  setOrientation(HORIZONTAL);
  setGravity(Gravity.CENTER_VERTICAL);
  setLayoutDirection(LAYOUT_DIRECTION_RTL);
  setPadding(Ui.dp(c,4),Ui.dp(c,4),Ui.dp(c,4),Ui.dp(c,4));
  setBackground(HomeDashboard.tap(c,integrated?0x00000000:HomeDashboard.SURFACE,integrated?0:HomeDashboard.EDGE,integrated?0:16));
  setFocusable(true);
  setOnClickListener(v->openDetails());
  if(c instanceof Activity a)for(int i=0;i<cards.length;i++){
   TextView card=HomeDashboard.label(a,"",11,HomeDashboard.SECONDARY,true);
   card.setGravity(Gravity.CENTER);
   card.setMaxLines(3);
   card.setMinHeight(Ui.dp(c,integrated?43:52));
   card.setPadding(Ui.dp(c,2),Ui.dp(c,3),Ui.dp(c,2),Ui.dp(c,3));
   card.setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
   cards[i]=card;
   LayoutParams p=new LayoutParams(0,-2,1);
   p.setMarginStart(Ui.dp(c,2));p.setMarginEnd(Ui.dp(c,2));addView(card,p);
  }
  update();
 }

 static int connectedScreens(){
  RelayServer relay=RelayServer.active;
  return relay==null?0:relay.clients();
 }
 void update(){
  if(!(getContext() instanceof Activity a))return;
  String provider=AiPreferences.provider(a);
  boolean configured=AiPreferences.memoryOnly(a)||
    (AiPreferences.NATIVE.equals(provider)?AiPreferences.canTranslate(a):
      AiPreferences.LOCAL.equals(provider)?Status.modelReady:
      AiPreferences.cloud(a)&&(AiPreferences.sessionOnly(provider)||AiPreferences.GOOGLE.equals(provider)||
        !AiPreferences.prefs(a).getString(provider+".key","").isEmpty()));
  boolean capture=CaptureService.receivingFrames();
  Activity player=LiveTools.player();
  boolean video=capture || (player instanceof XboxActivity xbox&&xbox.hasRecentVideo()) ||
    (player!=null&&PhoneVideoPreview.latest!=null);
  boolean pc="pc".equals(SourcePathsActivity.selected(a))&&player==null&&!Status.captureActive;
  boolean phone="phone".equals(a.getSharedPreferences("reading",0).getString("displayTarget","tv"));
  int clients=connectedScreens();
  Status.Problem source=selectedProblem(a), engine=Status.engineProblem(provider);
  SessionHealth.Snapshot next=SessionHealth.resolve(pc,video,configured,
    CaptureService.engineReady(),phone,clients,ReadingOptions.translationEnabled(a),
    CaptureService.sessionReading(),source!=null,engine!=null);
  if(!next.equals(shown)){
   shown=next;
   SessionHealth.Signal[] signals={next.source(),next.engine(),next.display(),next.translation()};
   StringBuilder description=new StringBuilder("حالة الجلسة");
   for(int i=0;i<signals.length;i++){
    SessionHealth.Signal value=signals[i];
    int fg,bg;
    switch(value.tone()){
     case READY -> {fg=0xff9af9d9;bg=0xff203e3b;}
     case WAITING -> {fg=0xffd7bc86;bg=0xff443722;}
     case ERROR -> {fg=0xffffb9be;bg=0xff532b36;}
     default -> {fg=0xffbfd2e0;bg=0xff26394a;}
    }
    String header=LABELS[i]+"\n";
    if(integrated){
     android.text.SpannableString caption=new android.text.SpannableString(header+value.label());
     caption.setSpan(new android.text.style.ForegroundColorSpan(fg),header.length(),caption.length(),
        android.text.Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);
     cards[i].setTextColor(0xffd5e1eb);
     cards[i].setText(caption);
    }else{
     cards[i].setText(header+value.label());
     cards[i].setTextColor(fg);
     cards[i].setBackground(HomeDashboard.shape(a,bg,0,10));
    }
    description.append("، ").append(LABELS[i]).append(": ").append(value.label());
   }
   setContentDescription(description.append("، اضغط للتفاصيل").toString());
  }
  if(details!=null&&details.isShowing()){String text=detailsText();if(!text.equals(lastDetails)){lastDetails=text;details.setMessage(text);refreshAction(a);}}
 }

 private static Status.Problem selectedProblem(Activity a){
  Status.Problem p=Status.sourceProblem();
  if(p==null)return null;
  Activity player=LiveTools.player();
  String source=player instanceof XboxActivity?"xbox":
    player instanceof NativeVideoActivity||player instanceof NativePlayStationActivity?"ps5":
    Status.captureActive?"capture":SourcePathsActivity.selected(a);
  return p.scope().equals(source)?p:null;
 }
 private String detailsText(){
  Context c=getContext();
  if(shown==null)return "";
  String text="١. مصدر اللعب: "+shown.source().label()+"\n٢. محرك الترجمة: "+shown.engine().label()+
    "\n٣. شاشة العرض: "+shown.display().label()+"\n٤. بدء الترجمة: "+shown.translation().label();
  Status.Problem source=selectedProblem((Activity)c), engine=Status.engineProblem(AiPreferences.provider(c));
  if(source!=null&&shown.source().tone()==SessionHealth.Tone.ERROR)text+="\n\n"+source.hint();
  if(engine!=null&&shown.engine().tone()==SessionHealth.Tone.ERROR)text+="\n\n"+engine.hint();
  Next next=next((Activity)c);
  if(next!=null)text+="\n\nالخطوة التالية: "+next.hint();
  else if(shown.translation().tone()==SessionHealth.Tone.READY)text+="\n\nالقراءة تعمل. فعّل النص الإنجليزي داخل اللعبة إذا ما ظهرت ترجمة.";
  else if(shown.translation().tone()!=SessionHealth.Tone.IDLE)text+="\n\nانتظر وصول الصورة وتجهيز الترجمة.";
  long age=SystemClock.elapsedRealtime()-Status.cardActivityAt;
  if(shown.translation().tone()==SessionHealth.Tone.READY&&age>=0&&age<2200&&!Status.cardActivity.isEmpty())
   text+="\n\nآخر بطاقة: "+Status.cardActivity;
  return text;
 }

 private record Next(String button,String hint,Runnable open) {}
 private Next next(Activity a){
  if(shown.source().tone()==SessionHealth.Tone.IDLE)
   return new Next("عرض خطوات الكمبيوتر","شغّل الترجمة في Dex على ويندوز وتحقق من ربط الشاشة هناك.",()->SourcePathsActivity.launch(a,"pc"));
  if(shown.source().tone()==SessionHealth.Tone.ERROR)
   return new Next("فتح المصدر","راجع اتصال جهاز اللعب ثم أعد فتح البث.",()->LiveTools.navigate(a,SourcePathsActivity.class));
  if(shown.engine().tone()==SessionHealth.Tone.ERROR||shown.engine().tone()==SessionHealth.Tone.WAITING)
   return new Next("فتح المترجم","جهّز نموذج العربية للمحلي، أو احفظ إعداد الخدمة واختبر اتصالها.",()->LiveTools.navigate(a,AiSettingsActivity.class));
  if(shown.source().tone()==SessionHealth.Tone.WAITING)
   return new Next("فتح مصدر اللعب","افتح اللعبة وشغّل البث حتى تصل الصورة.",()->{
    if(!LiveTools.returnToPlayer(a))SourcePathsActivity.launch(a,SourcePathsActivity.selected(a));
   });
  if(shown.display().tone()==SessionHealth.Tone.WAITING)
   return new Next("ربط الشاشة","اربط الشاشة، أو اختر عرض الترجمة على الجوال.",()->LiveTools.navigate(a,SecondScreenActivity.class));
  if(shown.translation().tone()==SessionHealth.Tone.IDLE){
   if(!ReadingOptions.translationEnabled(a))
    return new Next("خيارات القراءة","الترجمة الحية متوقفة في ضوابط القراءة؛ فعّلها ثم ابدأ الجلسة.",()->ReadingOptions.show(a));
   return new Next("الرجوع للجلسة","فعّل الترجمة الإنجليزية في اللعبة، ثم اضغط بدء الترجمة.",()->{
    if(!LiveTools.returnToPlayer(a))SourcePathsActivity.launch(a,SourcePathsActivity.selected(a));
   });
  }
  return null;
 }
 private void refreshAction(Activity a){
  if(details==null)return;
  Button button=details.getButton(DialogInterface.BUTTON_POSITIVE);
  Next next=next(a);
  button.setVisibility(next==null?View.GONE:View.VISIBLE);
  if(next!=null)button.setText(next.button());
 }
 private void openDetails(){
  Context c=getContext();
  if(!(c instanceof Activity a)||shown==null||a.isFinishing())return;
  AlertDialog.Builder dialog=new AlertDialog.Builder(a).setTitle("حالة الجلسة").setMessage(lastDetails=detailsText())
      .setNegativeButton("إغلاق",null);
  dialog.setPositiveButton("متابعة",(d,w)->{
   Next live=next(a);if(live!=null)live.open().run();
  });
  if(shown.display().tone()!=SessionHealth.Tone.IDLE
      &&!"phone".equals(c.getSharedPreferences("reading",0).getString("displayTarget","tv")))
   dialog.setNeutralButton("اختبار الشاشة",(d,w)->{
    if(!CaptureService.screenTest())c.startForegroundService(new Intent(c,CaptureService.class).setAction("test"));
   });
  details=dialog.create();details.setOnDismissListener(d->details=null);details.show();refreshAction(a);
 }

 private final Runnable refresh=new Runnable(){public void run(){update();ui.postDelayed(this,900);}};
 @Override protected void onAttachedToWindow(){super.onAttachedToWindow();if(scheduled)ui.post(refresh);}
 @Override protected void onDetachedFromWindow(){
  ui.removeCallbacks(refresh);
  if(details!=null)details.dismiss();
  super.onDetachedFromWindow();
 }
 static LinearLayout dock(Context c,android.view.View page){LinearLayout box=Ui.column(c);box.addView(new ConnectionBar(c));box.addView(page,new LinearLayout.LayoutParams(-1,0,1));return box;}
}
