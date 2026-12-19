// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;
import android.content.*;
import android.os.Bundle;
import android.widget.*;
import org.json.*;

public final class HistoryActivity extends Activity {
 private LinearLayout rows;private TextView status;private CheckBox savedLocal;private String pendingExport,pendingArchive;private boolean exportingLog,diagnostics;private TextView diagnosticText;private final android.os.Handler live=new android.os.Handler(android.os.Looper.getMainLooper());private final Runnable refreshDiagnostics=new Runnable(){public void run(){if(diagnostics)renderDiagnostics();live.postDelayed(this,1200);}};
 @Override public void onCreate(Bundle saved){LiveTools.theme(this);super.onCreate(saved);PipelineLog.bind(this);if(saved!=null)pendingArchive=saved.getString("sessionArchive");
  LinearLayout root=Ui.column(this);root.setBackgroundColor(Ui.BG);root.setPadding(Ui.dp(this,16),Ui.dp(this,16),Ui.dp(this,16),Ui.dp(this,16));SecondaryUi.heading(this,root,"","سجل الترجمة");
  LinearLayout notes=SecondaryUi.fold(this,root,"كيف يُحفظ السجل؟");
  notes.addView(Ui.text(this,"آخر 200 سطر محفوظة على هذا الجوال فقط. تصحيحك المعتمد يُستخدم تلقائيًا عند تكرار النص نفسه في اللعبة نفسها؛ لا نعتمد ناتج AI كتصحيح. التصحيحات المعتمدة محفوظة منفصلة حتى لو خرج السطر من آخر 200 سطر؛ المسح الصريح يحذفها أيضًا. السطور الآلية قد تكون خاطئة. لا يوجد رفع جماعي تلقائي.",14));
  notes.addView(Ui.text(this,"التشخيص يشمل آخر 400 حدث لكل البطاقات: النص الخام، المقبول والمستبعد، طلبات المحرك وأخطاءه وأوقات العرض. تتكرر الإطارات كعداد لتقليل التخزين. لا نسجل الصور أو المفاتيح.",14));
  LinearLayout tabs=new LinearLayout(this);SecondaryUi.button(this,tabs,"الترجمات المحفوظة",false,()->{diagnostics=false;render();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));SecondaryUi.button(this,tabs,"تشخيص كل البطاقات",false,()->{diagnostics=true;render();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));root.addView(tabs);
  CheckBox community=new CheckBox(this);SecondaryUi.choiceTint(community);community.setText("تنزيل التصحيحات العامة بعد مراجعتها تلقائيًا — لا يرفع سجلك");community.setTextColor(Ui.TEXT);community.setChecked(getSharedPreferences("reading",0).getBoolean("communityUpdates",true));community.setOnCheckedChangeListener((b,on)->{getSharedPreferences("reading",0).edit().putBoolean("communityUpdates",on).apply();if(on)CommunityCorrections.refresh(this);});root.addView(community);
  SecondaryUi.button(this,root,"تحديث التصحيحات المراجعة الآن",false,()->{status.setText("جارٍ تحديث التصحيحات؛ لا يُرفع السجل.");CommunityCorrections.refresh(this,true,()->{if(!isFinishing()&&!isDestroyed())status.setText(CommunityCorrections.syncStatus);});});
  CheckBox shared=new CheckBox(this);SecondaryUi.choiceTint(shared);shared.setText("تنزيل ترجمات ذاكرة Dex المشتركة");shared.setTextColor(Ui.TEXT);
  shared.setChecked(SharedDialogueMemory.receives(this));
  shared.setOnCheckedChangeListener((button,receive)->SharedDialogueMemory.setReceive(this,receive));root.addView(shared);
  SecondaryUi.button(this,root,"المساهمة في ذاكرة Dex المشتركة",false,this::sharedContribution);
  android.content.SharedPreferences writing=getSharedPreferences("reading",0);
  CheckBox enabled=new CheckBox(this);SecondaryUi.choiceTint(enabled);enabled.setText("حفظ الحوار في الذاكرة المحلية");enabled.setTextColor(Ui.TEXT);enabled.setChecked(writing.getBoolean("history",true));root.addView(enabled);
  CheckBox archive=new CheckBox(this);SecondaryUi.choiceTint(archive);archive.setText("أرشفة سجل الحوار لكل جلسة تلقائيًا");archive.setTextColor(Ui.TEXT);
  archive.setChecked(writing.getBoolean("archiveDialogueSessions",false));archive.setEnabled(enabled.isChecked());root.addView(archive);
  enabled.setOnCheckedChangeListener((b,on)->{writing.edit().putBoolean("history",on).apply();archive.setEnabled(on);});
  archive.setOnCheckedChangeListener((b,on)->writing.edit().putBoolean("archiveDialogueSessions",on).apply());
  root.addView(Ui.text(this,"ما تحتاج تعيد الاستيراد على نفس الجوال. الأرشيف اختياري، محلي، ويحتفظ بآخر 12 ملف جلسة لنقلها عند الحاجة.",13));
  SecondaryUi.button(this,root,"تصدير جلسة محفوظة (JSONL)",false,this::chooseSessionArchive);
  SecondaryUi.button(this,root,"مقارنة QuickMT وDeepL على الحوار نفسه",false,()->new AlertDialog.Builder(this).setTitle("مقارنة عادلة للمحركين").setMessage(EngineComparison.summary(DialogueStore.get(this).snapshot())).setPositiveButton("حسنًا",null).show());
  SecondaryUi.button(this,root,"تصدير سجل المقارنة مع الأوقات",false,this::exportLog);
  SecondaryUi.button(this,root,"تصدير حزمة اللعبة الحالية",false,()->new AlertDialog.Builder(this).setTitle("تصدير حزمة اللعبة الحالية").setItems(new String[]{"السطور التي صححتها فقط","الكل — ترجمة آلية تحتاج مراجعة"},(d,which)->export(which==0)).show());
  SecondaryUi.button(this,root,"استيراد تصحيحات Dex من ويندوز",false,()->startActivityForResult(
      new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("application/json"),802));
  savedLocal=new CheckBox(this);SecondaryUi.choiceTint(savedLocal);savedLocal.setText("استخدام الترجمات المحفوظة قبل المحرك");
  savedLocal.setTextColor(Ui.TEXT);savedLocal.setChecked(AiPreferences.preferSaved(this));
  savedLocal.setOnCheckedChangeListener((b,on)->AiPreferences.prefs(this).edit().putBoolean("preferSaved",on).apply());root.addView(savedLocal);
  SecondaryUi.button(this,root,"استيراد سجل الجوال أو ويندوز إلى الذاكرة المحلية (JSONL)",false,()->startActivityForResult(
      new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("*/*"),803));
  SecondaryUi.button(this,root,"مسح السجل المحلي",false,()->new AlertDialog.Builder(this).setMessage("مسح السجل والذاكرة والتصحيحات وأرشيف الجلسات من هذا الجوال؟").setPositiveButton("مسح",(d,w)->{try{DialogueStore.get(this).clear();PipelineLog.clear(this);render();}catch(Exception e){status.setText("تعذر مسح السجل؛ أعد المحاولة.");}}).setNegativeButton("إلغاء",null).show());
  status=Ui.text(this,"",13);root.addView(status);rows=Ui.column(this);root.addView(rows);SecondaryUi.button(this,root,"رجوع",false,this::finish);
  ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);render();
 }
 private void sharedContribution(){
  EditText token=new EditText(this);
  token.setInputType(android.text.InputType.TYPE_CLASS_TEXT|android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD);
  token.setHint("رمز المساهمة");
  new AlertDialog.Builder(this).setTitle("المساهمة في ذاكرة Dex المشتركة")
   .setMessage("بعد حفظ الرمز، يمكن إرسال نص حوار اللعبة ونتيجة DeepL إلى الذاكرة المشتركة. إيقاف المساهمة يحفظ ترجماتك على الجهاز.")
   .setView(token)
   .setNeutralButton("فتح صفحة الرمز",(dialog,which)->startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse(SharedDialogueMemory.HOME))))
   .setNegativeButton("إيقاف المساهمة",(dialog,which)->saveContribution(""))
   .setPositiveButton("تفعيل المساهمة",(dialog,which)->saveContribution(token.getText().toString())).show();
 }
 private void saveContribution(String token){
  try{SharedDialogueMemory.saveToken(this,token);status.setText(token.isBlank()?"المساهمة متوقفة.":"حُفظ رمز المساهمة.");}
  catch(Exception error){status.setText("تعذر حفظ رمز المساهمة. تحقق من الرمز وحاول مرة أخرى.");}
 }
 private void render(){rows.removeAllViews();diagnosticText=null;if(diagnostics){diagnosticText=Ui.text(this,"",14);diagnosticText.setTextIsSelectable(true);rows.addView(diagnosticText);renderDiagnostics();return;}JSONArray lines=DialogueStore.get(this).snapshot();status.setText("عدد الأسطر: "+lines.length());
  for(int i=lines.length()-1;i>=0;i--){JSONObject entry=lines.optJSONObject(i);if(entry==null)continue;
   LinearLayout card=SecondaryUi.card(this,rows,entry.optString("game")+" · "+entry.optString("mode")+(entry.optBoolean("reviewed")?" · مراجع":""));
   TextView english=Ui.text(this,entry.optString("source"),15);english.setTextDirection(android.view.View.TEXT_DIRECTION_LTR);english.setTextIsSelectable(true);card.addView(english);
   String warning=TranslationQuality.warning(entry.optString("source"),entry.optString("arabic"));if(!warning.isEmpty())card.addView(Ui.text(this,"⚠ "+warning,13));
   TextView arabic=Ui.text(this,entry.optString("arabic"),18);arabic.setTextIsSelectable(true);card.addView(arabic);card.addView(Ui.text(this,entry.optString("engine")+" · قراءة "+entry.optLong("read_ms")+" ms · ترجمة "+entry.optLong("translation_ms")+" ms · إجمالي "+entry.optLong("total_ms")+" ms",12));
   Ui.button(this,card,"تقييم: ترجمة صحيحة",false,()->{DialogueStore.get(this).rate(entry.optLong("id"),1);status.setText("تم تقييم السطر كصحيح؛ ليس تصحيحًا عامًا ولا يُرفع تلقائيًا.");});
   Ui.button(this,card,"تقييم: فيها خطأ",false,()->{DialogueStore.get(this).rate(entry.optLong("id"),-1);status.setText("سُجل الخطأ للمقارنة؛ صحّح السطر أو أبلغ عنه للمراجعة.");});
   Ui.button(this,card,entry.optBoolean("reported")?"إعادة فتح بلاغ هذا السطر":"الإبلاغ عن خطأ لغوي للمراجعة",false,()->report(entry));
   Ui.button(this,card,"تصحيح واعتماد هذا السطر",false,()->{EditText edit=new EditText(this);edit.setText(entry.optString("arabic"));new AlertDialog.Builder(this).setTitle("تصحيح الترجمة العربية").setView(edit).setPositiveButton("اعتماد",(d,w)->{try{DialogueStore.get(this).revise(entry.optLong("id"),edit.getText().toString());render();}catch(Exception e){status.setText("تعذر حفظ التصحيح؛ افحص النص والمساحة المتاحة.");}}).setNegativeButton("إلغاء",null).show();});
  }
 }
 @Override protected void onResume(){super.onResume();live.removeCallbacks(refreshDiagnostics);live.post(refreshDiagnostics);}
 @Override protected void onPause(){live.removeCallbacks(refreshDiagnostics);super.onPause();}
 private void renderDiagnostics(){if(diagnosticText==null)return;JSONArray events=PipelineLog.snapshot(this);status.setText("التشخيص: "+events.length()+" حدث · عرض آخر 40 · التصدير يشمل الجميع");StringBuilder text=new StringBuilder();for(int i=events.length()-1;i>=Math.max(0,events.length()-40);i--){JSONObject e=events.optJSONObject(i);if(e==null)continue;text.append(new java.text.SimpleDateFormat("HH:mm:ss",java.util.Locale.ROOT).format(new java.util.Date(e.optLong("last_time",e.optLong("time"))))).append(" · ").append(e.optString("channel")).append(" · ").append(e.optString("state")).append(" · ×").append(e.optInt("repeats",1)).append('\n');if(!e.optString("source").isEmpty())text.append(e.optString("source")).append('\n');if(!e.optString("accepted_text").isEmpty())text.append("الحوار المقبول: ").append(e.optString("accepted_text")).append('\n');if(!e.optString("arabic").isEmpty())text.append(e.optString("arabic")).append('\n');if(e.has("error_code"))text.append("السبب: ").append(e.optString("error_code")).append(" · HTTP ").append(e.optInt("http_status")).append('\n');text.append('\n');}String value=text.toString();if(!diagnosticText.getText().toString().equals(value))diagnosticText.setText(value);}
 private void report(JSONObject entry){
  String body="اللعبة: "+entry.optString("game")+"\nالمحرك: "+entry.optString("engine")+"\nEnglish:\n"+entry.optString("source")+"\nالعربية الحالية:\n"+entry.optString("original_arabic",entry.optString("arabic"))+"\nالتصحيح المقترح: "+(entry.optBoolean("reviewed")?entry.optString("arabic"):"غير محدد");
  new AlertDialog.Builder(this).setTitle("مراجعة البلاغ قبل نشره").setMessage(body+"\n\nسيُفتح GitHub لإرسال البلاغ من حسابك. لا ننشره نيابة عنك ولا نرسل السجل كاملًا.").setPositiveButton("نسخ البلاغ وفتح صفحة إرساله",(d,w)->{((android.content.ClipboardManager)getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("بلاغ ترجمة",body));DialogueStore.get(this).flag(entry.optLong("id"));try{startActivity(new Intent(Intent.ACTION_VIEW,android.net.Uri.parse("https://github.com/Tariq-220/ArabicGamesTranslator/issues/new?template=translation-error.yml")));status.setText("انسخ بيانات البلاغ في GitHub واضغط Submit. وُسِم السطر محليًا للمراجعة؛ لم يُرسل تلقائيًا.");}catch(ActivityNotFoundException e){status.setText("نُسخ البلاغ؛ افتح صفحة Issues في مستودع التطبيق لإرساله.");}render();}).setNegativeButton("إلغاء",null).show();
 }
 private void exportLog(){try{JSONArray entries=DialogueStore.get(this).snapshot();StringBuilder jsonl=new StringBuilder();jsonl.append(new JSONObject().put("type","session-metrics").put("provider",AiPreferences.provider(this)).put("version",Ui.version(this)).put("cards",ReadingCards.load(this)).put("effective_dialogue_region",new JSONArray(CaptureService.dialogueBounds()==null?ReadingCards.primary(this):CaptureService.dialogueBounds())).put("last_line",Status.metrics).put("last_inference",Status.cloudMetrics).put("frames",Status.framesRead).put("pipeline",PipelineMetrics.snapshot()).put("local_frame_ms",LocalTiming.interval(this)).put("local_settle_ms",LocalTiming.settle(this)).put("local_max_age_ms",LocalTiming.maxAge(this)).toString()).append('\n');for(int i=0;i<entries.length();i++)jsonl.append(entries.getJSONObject(i).toString()).append('\n');JSONArray events=PipelineLog.snapshot(this);for(int i=0;i<events.length();i++)jsonl.append(events.getJSONObject(i).toString()).append('\n');pendingExport=jsonl.toString();exportingLog=true;startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("application/octet-stream").addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,"comparison-phone.jsonl"),801);}catch(Exception e){status.setText("تعذر تصدير السجل.");}}
 private void export(boolean reviewed){try{exportingLog=false;String game=AiPreferences.game(this);pendingExport=DialogueStore.get(this).pack(game,reviewed);startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("application/json").addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,"ArabicGames-Pack.json"),801);}catch(Exception e){status.setText("لا توجد سطور مناسبة للعبة المختارة. صحّح سطرًا أو اختر تصدير الكل، وتأكد من اسم اللعبة في إعدادات المحرك.");}}
 private void chooseSessionArchive(){
  java.io.File[] files=DialogueStore.get(this).sessionArchives();
  if(files.length==0){status.setText("ما فيه جلسة مؤرشفة. فعّل الأرشفة والعب حتى يظهر حوار.");return;}
  var date=java.text.DateFormat.getDateTimeInstance(java.text.DateFormat.MEDIUM,java.text.DateFormat.SHORT);
  String[] labels=new String[files.length];
  for(int i=0;i<files.length;i++)labels[i]=(i+1)+" · "+date.format(new java.util.Date(files[i].lastModified()));
  new AlertDialog.Builder(this).setTitle("اختر جلسة للتصدير").setItems(labels,(d,which)->{
   pendingArchive=files[which].getName();
   try{startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("application/octet-stream")
      .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_TITLE,pendingArchive),804);}
   catch(ActivityNotFoundException error){pendingArchive=null;status.setText("تعذر فتح اختيار مكان حفظ الملف.");}
  }).show();
 }
 @Override protected void onSaveInstanceState(Bundle out){super.onSaveInstanceState(out);out.putString("sessionArchive",pendingArchive);}
 @Override protected void onActivityResult(int request,int result,Intent data){super.onActivityResult(request,result,data);
  if(request==804){
   String name=pendingArchive;pendingArchive=null;
   if(result==RESULT_OK&&data!=null&&data.getData()!=null&&name!=null){
    var uri=data.getData();
    java.util.concurrent.CompletableFuture.supplyAsync(()->{
     try(var out=getContentResolver().openOutputStream(uri)){
      DialogueStore.get(this).copySessionArchive(name,out);return true;
     }catch(Exception error){return false;}
    }).thenAccept(ok->runOnUiThread(()->{if(!isFinishing()&&!isDestroyed())status.setText(ok?"تم تصدير الجلسة. ترجماتها المحفوظة تُستخدم على هذا الجوال بدون إعادة استيراد.":"تعذر تصدير الجلسة، جرّب مرة أخرى.");}));
   }
   return;
  }
  if(request==802&&result==RESULT_OK&&data!=null){importReviewed(data.getData());return;}
  if(request==803&&result==RESULT_OK&&data!=null){importComparisonHistory(data.getData());return;}
  if(request!=801)return;if(result==RESULT_OK&&data!=null&&pendingExport!=null){try(java.io.OutputStream out=getContentResolver().openOutputStream(data.getData())){out.write(pendingExport.getBytes(java.nio.charset.StandardCharsets.UTF_8));status.setText(exportingLog?"تم تصدير السجل مع أوقات القراءة والترجمة. لا يحتوي مفاتيح أو بيانات ربط.":"تم التصدير. يمكنك استيراد الحزمة من الصفحة الرئيسية لتسريع السطور المعروفة.");}catch(Exception e){status.setText("تعذر حفظ ملف الحزمة.");}}pendingExport=null;}
 private void importComparisonHistory(android.net.Uri uri){
  if(uri==null)return;
  status.setText("جارٍ استيراد السجل على الجوال…");
  java.util.concurrent.CompletableFuture.supplyAsync(()->{
   try(var input=getContentResolver().openInputStream(uri)){
    if(input==null)throw new java.io.IOException("No history file");
    var reader=new java.io.BufferedReader(new java.io.InputStreamReader(input,java.nio.charset.StandardCharsets.UTF_8));
    return DialogueStore.get(this).importComparisonHistory(reader);
   }catch(Exception error){return -1;}
  }).thenAccept(count->runOnUiThread(()->{
   if(count>0)AiPreferences.prefs(this).edit().putBoolean("preferSaved",true).apply();
   if(isDestroyed()||isFinishing())return;
   if(count>0){
    savedLocal.setChecked(true);
    status.setText("أُضيف "+count+" سطرًا. تُستخدم الذاكرة المحلية قبل المحرك.");
   }else if(count==0)status.setText("لم تُضف سطور جديدة. اختر سجل المقارنة JSONL المصدّر من الجوال أو ويندوز.");
   else status.setText("تعذر إكمال استيراد سجل المقارنة.");
  }));
 }
 private void importReviewed(android.net.Uri uri){
  if(uri==null)return;
  java.util.concurrent.CompletableFuture.supplyAsync(()->{
   try(var input=getContentResolver().openInputStream(uri);var bytes=new java.io.ByteArrayOutputStream()){
    if(input==null)throw new java.io.IOException("Missing pack");
    byte[] chunk=new byte[8192];
    for(int n;(n=input.read(chunk))!=-1;){
     if(bytes.size()+n>2_000_000)throw new java.io.IOException("Pack too large");
     bytes.write(chunk,0,n);
    }
    return "أُضيف "+DialogueStore.get(this).importReviewed(bytes.toString("UTF-8"))+" تصحيحًا.";
   }catch(Exception error){return "تعذر استيراد الحزمة. اختر ملف التصحيحات المراجعة من Dex.";}
  }).thenAccept(message->runOnUiThread(()->{if(!isDestroyed()&&!isFinishing())status.setText(message);}));
 }

}
