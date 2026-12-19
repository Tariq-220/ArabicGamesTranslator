// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;
import android.os.Bundle;
import android.text.InputType;
import android.view.*;
import android.widget.*;

public final class AiSettingsActivity extends Activity {
 private String[] providers={AiPreferences.LOCAL,AiPreferences.GEMINI,AiPreferences.OPENAI,AiPreferences.DEEPL,AiPreferences.GOOGLE,AiPreferences.NATIVE};
 private boolean online(String p){return !AiPreferences.LOCAL.equals(p)&&!AiPreferences.NATIVE.equals(p);}
 private Spinner provider,modelChoice;private EditText model,game,key;private CheckBox consent;private TextView feedback;
 private String editingProvider;
 private final java.util.Map<String,String> keyDrafts=new java.util.HashMap<>(),modelDrafts=new java.util.HashMap<>();
 private TextView keyCaption;private Button apiLink;
 private CheckBox fast,deepLFast;private Button testButton,sessionUse;
 private static final java.util.concurrent.atomic.AtomicBoolean API_TEST_RUNNING=new java.util.concurrent.atomic.AtomicBoolean();
 private Button saveButton,deviceTest;
 private CheckBox reviewedOnly;
 private com.google.mlkit.nl.translate.Translator localTest;
 private static final class Draft {
  final java.util.Map<String,String> keys=new java.util.HashMap<>(),models=new java.util.HashMap<>();
  String provider,game;boolean consent,fast,deepLFast;
 }
 @Override public void onCreate(Bundle saved){
  LiveTools.theme(this);super.onCreate(saved);getWindow().setStatusBarColor(Ui.BG);getWindow().setNavigationBarColor(Ui.BG);
  Draft retained=(Draft)getLastNonConfigurationInstance();if(retained!=null){keyDrafts.putAll(retained.keys);modelDrafts.putAll(retained.models);}
  getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
  LinearLayout root=Ui.column(this);root.setPadding(Ui.dp(this,16),Ui.dp(this,16),Ui.dp(this,16),Ui.dp(this,20));root.setBackgroundColor(Ui.BG);
  SecondaryUi.heading(this,root,"المترجم","محرك الترجمة");
  LinearLayout choice=SecondaryUi.card(this,root,"١. اختر المحرك");
  TextView installed=HomeDashboard.label(this,"المحرك المحفوظ: "+AiPreferences.label(AiPreferences.provider(this)),12,HomeDashboard.SECONDARY,false);
  installed.setTag("saved-engine");choice.addView(installed);
  provider=SecondaryUi.selector(this);
  provider.setMinimumHeight(Ui.dp(this,50));
  provider.setContentDescription("اختيار محرك الترجمة");
  provider.setAdapter(optionAdapter(java.util.Arrays.stream(providers).map(AiPreferences::label).toArray(String[]::new)));LinearLayout engineRow=new LinearLayout(this);engineRow.setOrientation(LinearLayout.HORIZONTAL);engineRow.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);
  choice.addView(provider,new LinearLayout.LayoutParams(-1,-2));
  LinearLayout engine=SecondaryUi.card(this,root,null);
  TextView configuration=HomeDashboard.label(this,"",16,Ui.TEXT,true);
  configuration.setTag("engine-step-heading");engine.addView(configuration);
  TextView guide=HomeDashboard.label(this,"",12,HomeDashboard.SECONDARY,false);
  engine.addView(guide);
  TextView modelTitle=HomeDashboard.label(this,"النموذج",13,Ui.TEXT,true);
  engine.addView(modelTitle);
  apiLink=SecondaryUi.button(this,engineRow,"API ↗",false,()->{
   String selected=providers[provider.getSelectedItemPosition()];String url;
   if(AiPreferences.NATIVE.equals(selected)){LiveTools.navigate(this,LocalModelsActivity.class);return;}
   if(AiPreferences.GEMINI.equals(selected))url="https://aistudio.google.com/apikey";
   else if(AiPreferences.OPENAI.equals(selected))url="https://platform.openai.com/api-keys";
   else if(AiPreferences.DEEPL.equals(selected))url="https://www.deepl.com/your-account/keys";
   else {feedback.setText("المحرك المختار لا يحتاج مفتاح خدمة سحابية.");return;}
   try{startActivity(new android.content.Intent(android.content.Intent.ACTION_VIEW,android.net.Uri.parse(url)));}catch(android.content.ActivityNotFoundException e){feedback.setText("ثبّت متصفحًا لفتح صفحة المفتاح.");}
  });
  apiLink.setLayoutParams(new LinearLayout.LayoutParams(-2,-2));apiLink.setMinWidth(Ui.dp(this,76));
  modelChoice=SecondaryUi.selector(this);modelChoice.setTag("model-choice");modelChoice.setMinimumHeight(Ui.dp(this,52));engine.addView(modelChoice,new LinearLayout.LayoutParams(-1,-2));
  model=field(engine,InputType.TYPE_CLASS_TEXT);model.setHint("اسم نموذج مخصص — خيار متقدم فقط");model.setVisibility(View.GONE);
  keyCaption=Ui.text(this,"مفتاح الخدمة (API)",14);
  engineRow.addView(keyCaption,0,new LinearLayout.LayoutParams(0,-2,1));
  engine.addView(engineRow,new LinearLayout.LayoutParams(-1,-2));
  key=field(engine,InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_PASSWORD);
  key.setTag("api-key");model.setTag("api-model");provider.setTag("api-provider");key.setSaveEnabled(false);key.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
  deviceTest=SecondaryUi.button(this,engine,"تنزيل نموذج ML Kit واختباره",false,this::testLocal);
  consent=new CheckBox(this);SecondaryUi.choiceTint(consent);consent.setText("أوافق على إرسال نص الحوار والسياق إلى الخدمة المختارة وتطبيق تكلفتها وسياساتها.");consent.setTextColor(Ui.TEXT);consent.setChecked(AiPreferences.cloud(this));engine.addView(consent);
  testButton=SecondaryUi.button(this,engine,"حفظ واختبار API",false,this::testApi);testButton.setTag("api-test");
  feedback=Ui.text(this,"",13);feedback.setTag("engine-feedback");
  LinearLayout memory=SecondaryUi.fold(this,root,"الذاكرة والتصحيحات");
  CheckBox savedText=new CheckBox(this);SecondaryUi.choiceTint(savedText);
  savedText.setText("أولوية ترجمات اللعب المحفوظة");
  savedText.setTextColor(Ui.TEXT);
  savedText.setChecked(AiPreferences.preferSaved(this));
  savedText.setOnCheckedChangeListener((view,on)->AiPreferences.prefs(this).edit().putBoolean("preferSaved",on).apply());
  memory.addView(savedText);
  CheckBox reviewedUpdates=new CheckBox(this);SecondaryUi.choiceTint(reviewedUpdates);
  reviewedUpdates.setText("تحديث التصحيحات المراجعة تلقائيًا");
  reviewedUpdates.setTextColor(Ui.TEXT);
  reviewedUpdates.setChecked(getSharedPreferences("reading",0).getBoolean("communityUpdates",true));
  reviewedUpdates.setOnCheckedChangeListener((view,on)->{
   getSharedPreferences("reading",0).edit().putBoolean("communityUpdates",on).apply();
   if(on)CommunityCorrections.refresh(this,true,null);
  });
  memory.addView(reviewedUpdates);
  reviewedOnly=new CheckBox(this);SecondaryUi.choiceTint(reviewedOnly);
  reviewedOnly.setText("الترجمات المراجعة فقط");
  reviewedOnly.setTextColor(Ui.TEXT);
  reviewedOnly.setChecked(AiPreferences.memoryOnly(this));
  memory.addView(reviewedOnly);
  LinearLayout advanced=SecondaryUi.fold(this,root,"اللعبة وسياق الحوار");
  advanced.addView(Ui.text(this,"اسم اللعبة للسياق",15));game=field(advanced,InputType.TYPE_CLASS_TEXT);game.setText(AiPreferences.prefs(this).getString("game","Grand Theft Auto VI"));
  LinearLayout games=new LinearLayout(this);games.setOrientation(LinearLayout.HORIZONTAL);Button gta=SecondaryUi.button(this,games,"GTA 6",false,()->game.setText("Grand Theft Auto VI"));Button rdr=SecondaryUi.button(this,games,"Red Dead 2",false,()->game.setText("Red Dead Redemption 2"));gta.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));rdr.setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));advanced.addView(games);
  fast=new CheckBox(this);SecondaryUi.choiceTint(fast);fast.setText("سياق أقصر لـGemini · قد تقل دقة الحوار");fast.setTextColor(Ui.TEXT);fast.setChecked(AiPreferences.prefs(this).getBoolean("geminiFast",false));advanced.addView(fast);
  deepLFast=new CheckBox(this);SecondaryUi.choiceTint(deepLFast);deepLFast.setText("سياق أقصر لـDeepL · قد تقل دقة الحوار");deepLFast.setTextColor(Ui.TEXT);deepLFast.setChecked(AiPreferences.prefs(this).getBoolean("deeplFast",false));advanced.addView(deepLFast);
  if(retained!=null){game.setText(retained.game);consent.setChecked(retained.consent);fast.setChecked(retained.fast);deepLFast.setChecked(retained.deepLFast);}
  provider.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){
   public void onNothingSelected(android.widget.AdapterView<?> parent){}
   public void onItemSelected(android.widget.AdapterView<?> parent,View v,int position,long id){
    String p=providers[position];if(p.equals(editingProvider))return;
    if(editingProvider!=null){keyDrafts.put(editingProvider,key.getText().toString());modelDrafts.put(editingProvider,model.getText().toString());}
    editingProvider=p;if(sessionUse!=null)sessionUse.setVisibility(AiPreferences.LOCAL.equals(p)?View.GONE:View.VISIBLE);deviceTest.setVisibility(AiPreferences.LOCAL.equals(p)?View.VISIBLE:View.GONE);boolean online=online(p),needsKey=online&&!AiPreferences.GOOGLE.equals(p);model.setEnabled(needsKey&&!AiPreferences.DEEPL.equals(p));keyCaption.setVisibility(needsKey?View.VISIBLE:View.GONE);apiLink.setVisibility(needsKey||AiPreferences.NATIVE.equals(p)?View.VISIBLE:View.GONE);apiLink.setText(AiPreferences.NATIVE.equals(p)?"نماذج ↓":"API ↗");key.setEnabled(needsKey);key.setVisibility(needsKey?View.VISIBLE:View.GONE);consent.setEnabled(online);consent.setVisibility(online?View.VISIBLE:View.GONE);
    fast.setVisibility(AiPreferences.GEMINI.equals(p)?View.VISIBLE:View.GONE);deepLFast.setVisibility(AiPreferences.DEEPL.equals(p)?View.VISIBLE:View.GONE);testButton.setVisibility(online?View.VISIBLE:View.GONE);testButton.setText(needsKey?"حفظ واختبار API":"حفظ واختبار الاتصال");
    model.setText(modelDrafts.getOrDefault(p,AiPreferences.prefs(AiSettingsActivity.this).getString(p+".model",AiPreferences.defaultModel(p))));key.setText(keyDrafts.getOrDefault(p,""));showModelChoices(p,model.getText().toString());
    boolean stored=!AiPreferences.prefs(AiSettingsActivity.this).getString(p+".key","").isEmpty();
    boolean local=AiPreferences.LOCAL.equals(p), nativeModel=AiPreferences.NATIVE.equals(p);
    configuration.setText(local?"٢. جهّز العربية على الجوال":nativeModel?"٢. جهّز النموذج المحلي":"٢. جهّز اتصال الخدمة");
    guide.setText(local?"نزّل النموذج أول مرة. بعدها يترجم بدون إنترنت.":
       nativeModel?"اختر نموذجًا محليًا، ثم افتح «نماذج» لتنزيله وتجربته.":
       needsKey?"اختر النموذج وأدخل المفتاح، ثم احفظ أو اختبر الاتصال.":"لا يحتاج مفتاحًا. يحتاج إنترنت وموافقتك على إرسال النص.");
    modelTitle.setVisibility(local||AiPreferences.GOOGLE.equals(p)?View.GONE:View.VISIBLE);
    modelChoice.setVisibility(local||AiPreferences.GOOGLE.equals(p)?View.GONE:View.VISIBLE);
    engineRow.setVisibility(needsKey||nativeModel?View.VISIBLE:View.GONE);
    if(sessionUse!=null)sessionUse.setVisibility(local?View.GONE:View.VISIBLE);
    key.setHint(stored?"مفتاح محفوظ — اتركه فارغًا للاحتفاظ به":"أدخل مفتاح الخدمة المختارة");
    feedback.setText(AiPreferences.GOOGLE.equals(p)?"Google يرسل النص عبر الإنترنت بدون مفتاح، وليس Google Cloud API الرسمي. يحتاج موافقتك وقد يتوقف أو يحدد الطلبات. لا يُرسل سياق الحوارات السابقة.":AiPreferences.sessionOnly(p)?"المفتاح يعمل لهذه الجلسة فقط، وسيحتاج إدخالًا بعد إنهاء عملية التطبيق.":stored?"يوجد مفتاح محفوظ لـ"+AiPreferences.label(p)+". الخانة الفارغة لا تعني أنه انحذف؛ الصق مفتاحًا جديدًا لاستبداله.":online?"لا يوجد مفتاح محفوظ لـ"+AiPreferences.label(p)+". الصق المفتاح وفعّل الموافقة ثم احفظ.":local?(Status.modelReady?"نموذج العربية جاهز.":"لم يتأكد جاهز النموذج بعد."):"المفاتيح غير مطلوبة لهذا المحرك.");
   }
  });
  String active=retained!=null?retained.provider:AiPreferences.provider(this);provider.setSelection(Math.max(0,java.util.Arrays.asList(providers).indexOf(active)));
  saveButton=SecondaryUi.button(this,engine,"حفظ المحرك والعودة",true,()->{
   if(reviewedOnly.isChecked()){
    AiPreferences.prefs(this).edit().putBoolean("reviewedOnly",true).apply();
    CaptureService.translationChanged();
    Status.message="تعمل الترجمات المراجعة فقط.";
    finish();return;
   }
   if(online(providers[provider.getSelectedItemPosition()])&&!consent.isChecked()){
    new android.app.AlertDialog.Builder(this).setTitle("الموافقة على إرسال الحوار")
     .setMessage("سيرسل التطبيق نص حوار اللعبة وسياقه إلى "+AiPreferences.label(providers[provider.getSelectedItemPosition()])+" لترجمته. تطبق سياسة الخدمة وتكلفة حسابك. هل توافق على حفظ هذا الاختيار؟")
     .setPositiveButton("أوافق وأحفظ",(dialog,which)->{consent.setChecked(true);saveButton.performClick();})
     .setNegativeButton("إلغاء",null).show();return;
   }
   try{
    String gameName=game.getText().toString();if(gameName.length()>100)throw new IllegalArgumentException("اسم اللعبة طويل جدًا؛ استخدم أقل من 100 حرف.");
    AiPreferences.save(this,providers[provider.getSelectedItemPosition()],model.getText().toString().trim(),gameName,key.getText().toString(),consent.isChecked());
    AiPreferences.prefs(this).edit().putBoolean("reviewedOnly",false).putBoolean("geminiFast",fast.isChecked()).putBoolean("deeplFast",deepLFast.isChecked()).apply();
    key.setText("");CaptureService.translationChanged();Status.message="تم اختيار محرك "+AiPreferences.label(AiPreferences.provider(this))+". ابدأ قراءة اللعبة للمقارنة.";finish();
   }catch(IllegalArgumentException e){feedback.setText(e.getMessage());feedback.requestRectangleOnScreen(new android.graphics.Rect(0,0,feedback.getWidth(),feedback.getHeight()));}
    catch(Exception e){feedback.setText("تعذر التخزين المشفّر ("+e.getClass().getSimpleName()+"). المفتاح ما زال بالخانة. افتح «اللعبة وسياق الحوار» واختر «استخدام لهذه الجلسة فقط» لتجاوز التخزين، وليس فحص صلاحية الخدمة.");}
  });
  sessionUse=SecondaryUi.button(this,advanced,"استخدام لهذه الجلسة فقط",false,()->{
   try{
    if(provider.getSelectedItemPosition()==0)throw new IllegalArgumentException("اختر Gemini أو OpenAI أو DeepL أولًا.");
    AiPreferences.useForSession(providers[provider.getSelectedItemPosition()],model.getText().toString().trim(),game.getText().toString(),key.getText().toString(),consent.isChecked(),provider.getSelectedItemPosition()==3?deepLFast.isChecked():fast.isChecked());
    key.setText("");CaptureService.translationChanged();Status.message="AI يعمل بمفتاح مؤقت في الذاكرة لهذه الجلسة فقط. لم يُحفظ على الجهاز.";finish();
   }catch(IllegalArgumentException e){feedback.setText(e.getMessage());}
  });
  String initialChoice=providers[provider.getSelectedItemPosition()];
  sessionUse.setVisibility(!AiPreferences.LOCAL.equals(initialChoice)?View.VISIBLE:View.GONE);
  engine.addView(feedback,new LinearLayout.LayoutParams(-1,-2));
  LinearLayout keys=SecondaryUi.fold(this,root,"إدارة المفاتيح المحفوظة");
  keys.addView(Ui.text(this,"المفتاح يُحفظ مشفّرًا على الجهاز ولا يُرسل إلى الشاشة.",13));
  SecondaryUi.button(this,keys,"حذف المفاتيح والرجوع للمحلي",false,()->{AiPreferences.clear(this);keyDrafts.clear();modelDrafts.clear();key.setText("");CaptureService.translationChanged();provider.setSelection(0);consent.setChecked(false);feedback.setText("حُذفت مفاتيح الخدمات من التطبيق وعاد المحرك إلى المحلي.");});
  ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);
 }
 private void testApi(){
  String p=providers[provider.getSelectedItemPosition()];if(AiPreferences.LOCAL.equals(p)||AiPreferences.NATIVE.equals(p)){feedback.setText("المحلي لا يحتاج API. افتح إدارة النماذج لاختبار جاهزيته.");return;}
  if(!consent.isChecked()){new android.app.AlertDialog.Builder(this).setTitle("اختبار اتصال المحرك").setMessage("سنرسل عبارة اختبار قصيرة إلى "+AiPreferences.label(p)+" باستخدام مفتاحك. الاختبار قد يُحتسب من رصيد API. هل توافق؟").setPositiveButton("أوافق وأختبر",(d,w)->{consent.setChecked(true);testButton.performClick();}).setNegativeButton("إلغاء",null).show();return;}
  if(!API_TEST_RUNNING.compareAndSet(false,true)){feedback.setText("يوجد اختبار جارٍ؛ انتظر نتيجته ثم أعد الضغط.");return;}
  String selectedModel=model.getText().toString().trim(),gameName=game.getText().toString(),typed=key.getText().toString();boolean faster=AiPreferences.DEEPL.equals(p)?deepLFast.isChecked():fast.isChecked(),persisted=false;AiPreferences.Config config;
  try{
   if(gameName.length()>100)throw new IllegalArgumentException("اسم اللعبة طويل جدًا.");String value=AiPreferences.validateInput(p,selectedModel,typed,true);
   try{AiPreferences.save(this,p,selectedModel,gameName,typed,true);AiPreferences.prefs(this).edit().putBoolean("geminiFast",fast.isChecked()).putBoolean("deeplFast",deepLFast.isChecked()).commit();config=AiPreferences.read(this);persisted=true;key.setText("");keyDrafts.remove(p);key.setHint("مفتاح محفوظ ومتحقق من قراءته — اتركه فارغًا للاحتفاظ به");CaptureService.translationChanged();}
   catch(Exception storage){if(value.isEmpty()){AiPreferences.Config active=AiPreferences.read(this);value=active.provider.equals(p)?active.key:AiPreferences.key(this,p);}if(value.isEmpty()&&!AiPreferences.GOOGLE.equals(p))throw new IllegalArgumentException("لم يُحفظ أو يُقرأ المفتاح. الصقه من جديد؛ الاختبار لا يستطيع استخدام خانة فارغة.");config=new AiPreferences.Config(p,selectedModel,gameName,value,true,faster);}
  }catch(IllegalArgumentException error){API_TEST_RUNNING.set(false);feedback.setText(error.getMessage());return;}catch(Exception error){API_TEST_RUNNING.set(false);feedback.setText("تعذر قراءة التخزين المشفّر. المفتاح لم يُحذف؛ الصقه لإعادة الحفظ والاختبار.");return;}
  final AiPreferences.Config selected=config;final boolean durable=persisted;testButton.setEnabled(false);saveButton.setEnabled(false);CaptureService.suspendForApiTest(true);feedback.setText((durable?"✓ المفتاح محفوظ على الجهاز. ":"⚠ لم يُحفظ المفتاح؛ هذا الاختبار مؤقت فقط. ")+"جارٍ اختبار "+selected.label()+"…");
  Thread worker=new Thread(()->{String result;try{AiClient.Probe response=AiClient.probe(selected);if(durable)Status.clearEngine(selected.provider);result=(durable?"✓ المفتاح محفوظ ومقروء بعد الحفظ. ":"⚠ الاتصال يعمل لكن المفتاح لم يُحفظ؛ احتفظ به وأعد الحفظ. ")+"\n"+selected.label()+"\nزمن طلب الاختبار: "+response.ms+" ms\nالنتيجة: "+response.arabic+"\nهذا زمن الطلب فقط؛ لا يشمل قراءة اللعبة أو البث.";}catch(AiClient.Failure failure){if(durable)Status.reportEngine(selected.provider,"فشل اختبار الاتصال. راجع نتيجة الاختبار في المترجم.");result=(durable?"✓ المفتاح محفوظ؛ فشل الاتصال لا يحذفه. ":"⚠ لم يُحفظ المفتاح. ")+"\n"+failure.getMessage();}finally{CaptureService.suspendForApiTest(false);API_TEST_RUNNING.set(false);}String display=result;runOnUiThread(()->{if(isFinishing()||isDestroyed())return;testButton.setEnabled(true);saveButton.setEnabled(true);feedback.setText(display);feedback.requestRectangleOnScreen(new android.graphics.Rect(0,0,feedback.getWidth(),feedback.getHeight()));});},"provider-api-test");worker.setDaemon(true);worker.start();
 }
 private ArrayAdapter<String> optionAdapter(String[] values){return SecondaryUi.choices(this,values);}
 private void testLocal(){
  if(localTest!=null)return;
  deviceTest.setEnabled(false);
  feedback.setText("يجري تجهيز نموذج العربية…");
  var options=new com.google.mlkit.nl.translate.TranslatorOptions.Builder()
   .setSourceLanguage(com.google.mlkit.nl.translate.TranslateLanguage.ENGLISH)
   .setTargetLanguage(com.google.mlkit.nl.translate.TranslateLanguage.ARABIC).build();
  var translator=com.google.mlkit.nl.translate.Translation.getClient(options);
  localTest=translator;
  translator.downloadModelIfNeeded().addOnSuccessListener(unused->{
   if(localTest!=translator)return;
   translator.translate("Open the door.").addOnSuccessListener(result->{
    if(localTest!=translator)return;
    Status.modelReady=true;
    CaptureService.retryModel();
    finishLocalTest("النموذج جاهز. نتيجة الاختبار: "+result);
   }).addOnFailureListener(error->{if(localTest==translator)finishLocalTest("تم التنزيل، لكن تعذّر اختبار الترجمة. أعد المحاولة.");});
  }).addOnFailureListener(error->{if(localTest==translator)finishLocalTest("تعذّر تنزيل النموذج. تحقّق من الاتصال ومساحة التخزين.");});
 }
 private void finishLocalTest(String message){
  localTest.close();localTest=null;
  if(!isDestroyed()){deviceTest.setEnabled(true);feedback.setText(message);}
 }
 @Override protected void onDestroy(){
  if(localTest!=null){localTest.close();localTest=null;}
  super.onDestroy();
 }
 private void showModelChoices(String p,String desired){
  final String[] ids=ModelChoices.forProvider(p);boolean custom=ModelChoices.customAllowed(p);
  String[] labels=new String[ids.length+(custom?1:0)];System.arraycopy(ids,0,labels,0,ids.length);
  if(AiPreferences.DEEPL.equals(p)){labels[0]="DeepL — تلقائي";labels[1]="DeepL — أسرع (latency)";labels[2]="DeepL — تفضيل الجودة";}
  if(AiPreferences.LOCAL.equals(p))labels[0]="ML Kit · إنجليزي إلى عربي";
  if(custom)labels[ids.length]="نموذج مخصص… (متقدم)";
  int selected=-1;for(int i=0;i<ids.length;i++)if(ids[i].equals(desired))selected=i;
  if(selected<0)selected=custom?ids.length:0;
  modelChoice.setOnItemSelectedListener(null);modelChoice.setAdapter(optionAdapter(labels));modelChoice.setSelection(selected);
  modelChoice.setEnabled(ids.length>1||custom);model.setVisibility(selected==ids.length&&custom?View.VISIBLE:View.GONE);
  if(selected<ids.length)model.setText(ids[selected]);
  modelChoice.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener(){
   public void onNothingSelected(AdapterView<?> view){}
   public void onItemSelected(AdapterView<?> view,View row,int n,long id){
    if(!p.equals(editingProvider))return;
    if(n<ids.length){model.setText(ids[n]);modelDrafts.put(p,ids[n]);model.setVisibility(View.GONE);}
    else{model.setVisibility(View.VISIBLE);model.requestFocus();}
   }
  });
 }
 @Override public Object onRetainNonConfigurationInstance(){
  if(editingProvider!=null){keyDrafts.put(editingProvider,key.getText().toString());modelDrafts.put(editingProvider,model.getText().toString());}
  Draft draft=new Draft();draft.keys.putAll(keyDrafts);draft.models.putAll(modelDrafts);draft.provider=providers[provider.getSelectedItemPosition()];draft.game=game.getText().toString();draft.consent=consent.isChecked();draft.fast=fast.isChecked();draft.deepLFast=deepLFast.isChecked();return draft;
 }
 private EditText field(LinearLayout root,int input){EditText field=new EditText(this);field.setTextColor(Ui.TEXT);field.setHintTextColor(Ui.MUTED);field.setInputType(input);field.setSingleLine(true);field.setTextDirection(View.TEXT_DIRECTION_FIRST_STRONG);field.setGravity(Gravity.RIGHT|Gravity.CENTER_VERTICAL);field.setMaxLines(1);SecondaryUi.field(field);root.addView(field,new LinearLayout.LayoutParams(-1,-2));return field;}
}
