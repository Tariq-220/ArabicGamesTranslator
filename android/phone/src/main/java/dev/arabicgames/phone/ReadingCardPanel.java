// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;import android.os.Bundle;import android.graphics.Color;import android.graphics.drawable.GradientDrawable;import android.text.InputType;import android.view.*;import android.widget.*;import org.json.*;
/** The same settings panel in the standalone page and the live Xbox session. */
final class ReadingCardPanel extends LinearLayout {
 private final Activity activity;
 private FrameLayout previewHost;private ScrollView settings;private Button expand;private boolean expanded;
 private TextView diagnostics;private final android.os.Handler statusHandler=new android.os.Handler(android.os.Looper.getMainLooper());private final Runnable statusRefresh=new Runnable(){public void run(){if(diagnostics!=null&&card()!=null)diagnostics.setText(CardDiagnostics.summary(card().optString("id")));statusHandler.postDelayed(this,700);}};
 private JSONArray cards;private int selected;private LinearLayout root,detail;private Spinner picker;private boolean loading,editingOutput;
 ReadingCardPanel(Activity activity,Runnable close){super(activity);this.activity=activity;setOrientation(VERTICAL);setClickable(true);cards=ReadingCards.load(activity);root=Ui.column(activity);root.setBackgroundColor(Ui.BG);root.setPadding(Ui.dp(activity,12),Ui.dp(activity,8),Ui.dp(activity,12),Ui.dp(activity,8));
  LinearLayout shell=this;shell.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);shell.setBackgroundColor(Ui.BG);
  LinearLayout bar=new LinearLayout(activity);bar.setGravity(Gravity.CENTER_VERTICAL);
  var title=HomeDashboard.label(activity,"مناطق القراءة",19,Ui.TEXT,true);bar.addView(title,new LinearLayout.LayoutParams(0,-2,1));
  expand=SecondaryUi.button(activity,bar,"تكبير",false,()->{expanded=!expanded;placePreview();});
  expand.setTag("expand-card-preview");
  expand.setLayoutParams(new LinearLayout.LayoutParams(-2,Ui.dp(activity,48)));
  Button save=SecondaryUi.button(activity,bar,"حفظ",true,()->{
   ReadingCards.save(activity,cards);
   Toast.makeText(activity,"حُفظت إعدادات البطاقات",Toast.LENGTH_SHORT).show();
  });
  save.setLayoutParams(new LinearLayout.LayoutParams(-2,Ui.dp(activity,48)));
  Button back=SecondaryUi.button(activity,bar,"البث",false,close);
  back.setLayoutParams(new LinearLayout.LayoutParams(-2,Ui.dp(activity,48)));
  for(Button action:new Button[]{expand,save,back}){
   action.setMinWidth(0);action.setMinimumWidth(0);
   action.setPaddingRelative(Ui.dp(activity,11),0,Ui.dp(activity,11),0);
   LinearLayout.LayoutParams p=(LinearLayout.LayoutParams)action.getLayoutParams();p.setMarginStart(Ui.dp(activity,4));
   action.setLayoutParams(p);
  }
  title.setMaxLines(1);title.setEllipsize(android.text.TextUtils.TruncateAt.END);
  shell.addView(bar);
  previewHost=new FrameLayout(activity);previewHost.setTag("card-preview-host");shell.addView(previewHost);
  settings=new ScrollView(activity);settings.setTag("card-settings");settings.addView(root);
  shell.addView(settings,new LinearLayout.LayoutParams(-1,0,1));

  LinearLayout selection=SecondaryUi.card(activity,root,"البطاقة التي تريد تعديلها");
  picker=SecondaryUi.selector(activity);
  picker.setTag("reading-card-picker");picker.setContentDescription("اختيار بطاقة القراءة");
  picker.setMinimumHeight(Ui.dp(activity,48));
  refreshPicker();selection.addView(picker,new LinearLayout.LayoutParams(-1,-2));
  selection.addView(HomeDashboard.label(activity,"اسحب المربع لتحريكه، أو زاويته لتغيير حجمه.",12,HomeDashboard.SECONDARY,false));picker.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){public void onNothingSelected(android.widget.AdapterView<?> a){}public void onItemSelected(android.widget.AdapterView<?> a,View v,int i,long id){if(selected!=i)editingOutput=false;selected=i;render();}});
  detail=Ui.column(activity);root.addView(detail);
  LinearLayout imports=SecondaryUi.fold(activity,root,"استيراد أو استعادة تخطيط");
  Ui.button(activity,imports,"استيراد تخطيط ويندوز واعتماده",false,()->{android.content.Intent file=new android.content.Intent(android.content.Intent.ACTION_OPEN_DOCUMENT).setType("application/json").addCategory(android.content.Intent.CATEGORY_OPENABLE);try{activity.startActivityForResult(file,906);}catch(android.content.ActivityNotFoundException e){android.widget.Toast.makeText(activity,"لا يوجد منتقي ملفات",android.widget.Toast.LENGTH_LONG).show();}});
  Ui.button(activity,imports,"اعتماد إعدادات Dex الأساسية من ويندوز",false,()->{try{String previous=ReadingCards.load(activity).toString();activity.getSharedPreferences("reading",0).edit().putString("cards-before-dex-manual",previous).apply();cards=WindowsLayout.approved(activity);ReadingCards.baseline(activity,cards);ReadingCards.save(activity,cards);selected=0;refreshPicker();render();Toast.makeText(activity,"اعتُمد تخطيط ويندوز؛ حُفظ التخطيط السابق",Toast.LENGTH_SHORT).show();}catch(JSONException e){Toast.makeText(activity,"تعذر قراءة التخطيط الأساسي",Toast.LENGTH_SHORT).show();}});
  render();placePreview();
  shell.addOnLayoutChangeListener((view,l,t,r,b,ol,ot,or,ob)->{if(r-l!=or-ol||b-t!=ob-ot)placePreview();});
 }
 private JSONObject card(){return cards.optJSONObject(Math.min(selected,Math.max(0,cards.length()-1)));}
 private void refreshPicker(){String[] labels=new String[cards.length()];for(int i=0;i<labels.length;i++)labels[i]=(i+1)+" · "+cards.optJSONObject(i).optString("name");picker.setAdapter(SecondaryUi.choices(activity,labels,i->ReadingCards.COLORS[i%ReadingCards.COLORS.length]));picker.setSelection(Math.min(selected,cards.length()-1));}
 private void render(){if(detail==null||card()==null)return;loading=true;detail.removeAllViews();JSONObject c=card();int color=ReadingCards.COLORS[selected%ReadingCards.COLORS.length];GradientDrawable border=Ui.background(activity,Ui.CARD);border.setStroke(Ui.dp(activity,2),color);detail.setBackground(border);detail.setPadding(Ui.dp(activity,12),Ui.dp(activity,10),Ui.dp(activity,12),Ui.dp(activity,12));
  TextView name=Ui.text(activity,c.optString("name"),18);name.setTextColor(color);detail.addView(name);diagnostics=Ui.text(activity,CardDiagnostics.summary(c.optString("id")),13);diagnostics.setTag("card-diagnostics");Switch enabled=new Switch(activity);SecondaryUi.choiceTint(enabled);enabled.setText("dialogue".equals(c.optString("kind"))?"قراءة الحوار مفعّلة":"تفعيل البطاقة");enabled.setTextColor(Ui.TEXT);enabled.setChecked("dialogue".equals(c.optString("kind"))||c.optBoolean("enabled"));enabled.setEnabled(!"dialogue".equals(c.optString("kind")));enabled.setOnCheckedChangeListener((b,on)->put(c,"enabled",on));detail.addView(enabled);
  CardPreview preview=new CardPreview(activity,c,color,()->{ReadingCards.save(activity,cards);render();});preview.output=editingOutput;installPreview(preview);

  if("phone".equals(c.optString("kind")))phoneScenePicker();
  if("map".equals(c.optString("kind")))MapCardPolicy.picker(activity,detail,c,()->ReadingCards.save(activity,cards));
  if("tip".equals(c.optString("kind"))){
   detail.addView(Ui.text(activity,"موضع ترجمة التلميح",15));
   Spinner placement=SecondaryUi.selector(activity);
   placement.setAdapter(SecondaryUi.choices(activity,
       new String[]{"تحت التلميح","فوق التلميح"}));
   placement.setSelection(GameTip.above(c)?1:0);
   placement.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener(){
    @Override public void onNothingSelected(AdapterView<?> parent){}
    @Override public void onItemSelected(AdapterView<?> parent,View view,int position,long id){
     if(GameTip.above(c)==(position==1))return;
     try{c.put("tipPlacement",position==1?"above":"below");ReadingCards.save(activity,cards);}
     catch(JSONException ignored){}
    }
   });
   detail.addView(placement);
  }
  boolean labels=LabelPlacement.applies(c.optString("kind"));
  boolean separateOutput=!labels&&!"tip".equals(c.optString("kind"));
  if(!separateOutput)detail.addView(HomeDashboard.label(activity,"موضع الترجمة يتبع النص الملتقط. غيّر طريقة وضعها من خيارات البطاقة.",12,HomeDashboard.SECONDARY,false));
  LinearLayout numeric=SecondaryUi.fold(activity,detail,"ضبط المربعات بالأرقام");
  geometry(numeric,c,"source","مربع القراءة");
  if(separateOutput){geometry(numeric,c,"output","مربع الترجمة");
  LinearLayout resize=new LinearLayout(activity);Ui.button(activity,resize,"تكبير مربع الترجمة +",false,()->{ReadingCards.resizeOutput(c,1.2);render();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));Ui.button(activity,resize,"تصغير −",false,()->{ReadingCards.resizeOutput(c,1/1.2);render();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));numeric.addView(resize);}
  LinearLayout shape=SecondaryUi.fold(activity,detail,"الشكل والخط");
  LinearLayout timing=SecondaryUi.fold(activity,detail,"توقيت البطاقة");
  LinearLayout advanced=labels?null:SecondaryUi.fold(activity,detail,"خيارات الإطار");
  LinearLayout reader=SecondaryUi.fold(activity,detail,"محرك القراءة والتشخيص");
  OcrReaders.picker(activity,reader,c,()->ReadingCards.save(activity,cards));reader.addView(diagnostics);
  if("dialogue".equals(c.optString("kind"))){Switch recovery=new Switch(activity);SecondaryUi.choiceTint(recovery);recovery.setText("استعادة الحوار تلقائيًا إذا خرج عن المربع");recovery.setTextColor(Ui.TEXT);recovery.setChecked(activity.getSharedPreferences("reading",0).getBoolean("dialogueRecovery",true));recovery.setOnCheckedChangeListener((b,on)->{activity.getSharedPreferences("reading",0).edit().putBoolean("dialogueRecovery",on).apply();CaptureService.readingChanged();});timing.addView(recovery);}if("dialogue".equals(c.optString("kind")))SecondaryUi.button(activity,timing,"توقيت الحوار وتحسين السرعة  ›",false,()->LiveTools.navigate(activity,TimingActivity.class));
  String kind=c.optString("kind");
  if("dialogue".equals(kind)||"notification".equals(kind)){
   Switch legible=new Switch(activity);SecondaryUi.choiceTint(legible);
   legible.setText("dialogue".equals(kind)?"حوار واضح للتلفزيون · خط كبير بلا خلفية":"فقاعة تنبيه أوضح للتلفزيون · تحافظ على لون الأصل");
   legible.setTextColor(Ui.TEXT);legible.setChecked(ScreenCaptionStyle.enabled(c));
   legible.setOnCheckedChangeListener((button,checked)->put(c,ScreenCaptionStyle.KEY,checked));
   shape.addView(legible);
  }
  Spinner fonts=SecondaryUi.selector(activity);String[] fontIds={"noto","tajawal","cairo","changa","lalezar"};fonts.setAdapter(SecondaryUi.choices(activity,new String[]{"Noto Sans Arabic · متوسط","Tajawal · واضح","Cairo","Changa","Lalezar"}));int choice=java.util.Arrays.asList(fontIds).indexOf(c.optString("font","noto"));fonts.setSelection(Math.max(0,choice));fonts.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){public void onNothingSelected(android.widget.AdapterView<?> p){}public void onItemSelected(android.widget.AdapterView<?> p,View v,int i,long id){put(c,"font",fontIds[i]);}});shape.addView(Ui.text(activity,"خط البطاقة",16));shape.addView(fonts);
  if(labels)LabelPlacement.picker(activity,shape,c,()->ReadingCards.save(activity,cards));
  else {ReadingCardsActivity.number(shape,"حجم الخط",c.optInt("fontSize",28),4,96,1,v->{put(c,"fontSize",v);put(c,"matchSize",false);});ReadingCardsActivity.number(shape,"عتامة الخلفية %",c.optInt("background",72),0,100,5,v->put(c,"background",v));}ReadingCardsActivity.number(timing,"فاصل قراءة البطاقة · ms",c.optInt("intervalMs",450),16,2000,16,v->put(c,"intervalMs",v));ReadingCardsActivity.number(timing,"مدة بقاء البطاقة · ms",c.optInt("durationMs","phone".equals(c.optString("kind"))?8000:6500),1200,30000,100,v->put(c,"durationMs",v));ReadingCardsActivity.number(timing,"تدرج الظهور · ms",c.optInt("fadeMs",100),0,300,10,v->put(c,"fadeMs",v));
  if("notification".equals(c.optString("kind")))ReadingCardsActivity.number(timing,"مهلة قراءة التنبيه بعد اختفاء الأصل · ms",c.optInt("notificationHoldMs",1200),0,5000,100,v->put(c,"notificationHoldMs",v));
  if(!labels){Switch accent=new Switch(activity);SecondaryUi.choiceTint(accent);accent.setText("إطار فايس سيتي · حواف ملوّنة");accent.setTextColor(Ui.TEXT);accent.setChecked(c.optBoolean("accent"));accent.setOnCheckedChangeListener((b,on)->put(c,"accent",on));advanced.addView(accent);ReadingCardsActivity.number(advanced,"شفافية الإطار %",c.optInt("accentOpacity",100),0,100,5,v->put(c,"accentOpacity",v));ReadingCardsActivity.number(advanced,"قوة لون الإطار %",c.optInt("accentStrength",100),0,100,5,v->put(c,"accentStrength",v));}
  if("phone".equals(c.optString("kind"))){ReadingCardsActivity.number(timing,"إخفاء الفقاعات بعد إغلاق جوال اللعبة · ms",ReadingCards.phoneGoneMs(c),50,5000,50,v->put(c,"phoneGoneMs",v));Switch style=new Switch(activity);SecondaryUi.choiceTint(style);style.setText("فقاعات عائمة فقط · إيقافه يعرض لوحة المحادثة");style.setTextColor(Ui.TEXT);style.setChecked("floating".equals(c.optString("phoneStyle")));style.setOnCheckedChangeListener((b,on)->put(c,"phoneStyle",on?"floating":"panel"));shape.addView(style);}
  LinearLayout manage=SecondaryUi.fold(activity,detail,"إدارة البطاقة والقوالب");
  Ui.button(activity,manage,"إضافة منطقة قراءة ثانية بنفس التنسيق",false,()->{try{if(cards.length()>=16){Toast.makeText(activity,"الحد 16 بطاقة",Toast.LENGTH_SHORT).show();return;}JSONObject extra=new JSONObject(c.toString());extra.put("id","extra-"+java.util.UUID.randomUUID()).put("name",c.optString("name")+" · منطقة إضافية");if("dialogue".equals(extra.optString("kind")))extra.put("kind","text");cards.put(extra);selected=cards.length()-1;refreshPicker();render();ReadingCards.save(activity,cards);}catch(JSONException ignored){}});

  Ui.button(activity,manage,"استعادة إعداداتي الأساسية لهذه البطاقة",false,()->{JSONObject saved=ReadingCards.restore(activity,c.optString("id"));if(saved!=null){try{cards.put(selected,saved);}catch(JSONException ignored){}render();ReadingCards.save(activity,cards);}});
  Ui.button(activity,manage,"اعتماد الإعدادات الحالية كأساسية",false,()->{ReadingCards.save(activity,cards);ReadingCards.baseline(activity,cards);Toast.makeText(activity,"حُفظت إعداداتك الحالية للاستعادة",Toast.LENGTH_SHORT).show();});
  if(!"dialogue".equals(c.optString("kind")))Ui.button(activity,manage,"حذف البطاقة المحددة",false,()->{cards.remove(selected);selected=Math.max(0,selected-1);refreshPicker();render();ReadingCards.save(activity,cards);});
  Ui.button(activity,manage,"إضافة بطاقة من القوالب",false,()->{try{JSONArray defaults=ReadingCards.defaults(activity);String[] names=new String[defaults.length()-1];for(int i=1;i<defaults.length();i++)names[i-1]=defaults.getJSONObject(i).getString("name");new AlertDialog.Builder(activity).setTitle("قوالب دون تكرار البطاقات").setItems(names,(d,i)->{try{JSONObject chosen=defaults.getJSONObject(i+1);for(int n=0;n<cards.length();n++)if(chosen.getString("id").equals(cards.getJSONObject(n).optString("id"))){selected=n;refreshPicker();render();return;}cards.put(chosen);selected=cards.length()-1;refreshPicker();render();}catch(JSONException ignored){}}).show();}catch(JSONException ignored){}});
  loading=false;
 }
 private void phoneScenePicker(){
  java.util.List<String> ids=new java.util.ArrayList<>(), labels=new java.util.ArrayList<>();
  ids.add("auto");labels.add("تلقائي · منع التداخل");
  for(int i=0;i<cards.length();i++){
   JSONObject entry=cards.optJSONObject(i);
   if(entry!=null&&entry.optString("kind").equals("phone")){
    ids.add(entry.optString("id"));labels.add(entry.optString("name"));
   }
  }
  detail.addView(Ui.text(activity,"بطاقة الجوال المستخدمة في المشهد",14));
  Spinner scenes=SecondaryUi.selector(activity);
  scenes.setAdapter(SecondaryUi.choices(activity,labels.toArray(new String[0])));
  scenes.setSelection(Math.max(0,ids.indexOf(ReadingCards.phoneScene(activity))));
  scenes.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener(){
   public void onNothingSelected(AdapterView<?> view){}
   public void onItemSelected(AdapterView<?> view,View row,int position,long item){
    if(ids.get(position).equals(ReadingCards.phoneScene(activity)))return;
    if(position>0)for(int i=0;i<cards.length();i++){
     JSONObject entry=cards.optJSONObject(i);
     if(entry!=null&&ids.get(position).equals(entry.optString("id")))try{entry.put("enabled",true);}catch(JSONException ignored){}
    }
    activity.getSharedPreferences("reading",0).edit().putString("phoneCardScene",ids.get(position)).apply();
    ReadingCards.save(activity,cards);
   }
  });
  detail.addView(scenes);
 }
 private void geometry(LinearLayout panel,JSONObject c,String key,String title){LinearLayout fields=SecondaryUi.fold(activity,panel,title);float[] b=ReadingCards.bounds(c,key);String[] labels={"اليسار %","الأعلى %","العرض %","الارتفاع %"};for(int i=0;i<4;i++){final int index=i;ReadingCardsActivity.numeric(fields,labels[i],b[i]*100,i<2?0:3,i<2?97:100,.1,true,value->{float[] current=ReadingCards.bounds(c,key);current[index]=(float)(value/100);current[0]=Math.max(0,Math.min(current[0],1-current[2]));current[1]=Math.max(0,Math.min(current[1],1-current[3]));try{c.put(key,ReadingCards.box(current[0],current[1],current[0]+current[2],current[1]+current[3]));}catch(JSONException ignored){}});}}
 void onActivityResult(int request,int result,android.content.Intent data){if(request!=906||result!=Activity.RESULT_OK||data==null)return;try(java.io.InputStream in=activity.getContentResolver().openInputStream(data.getData())){java.io.ByteArrayOutputStream out=new java.io.ByteArrayOutputStream();byte[] buffer=new byte[4096];int n;while((n=in.read(buffer))!=-1){if(out.size()+n>64000)throw new java.io.IOException();out.write(buffer,0,n);}int count=WindowsLayout.apply(activity,out.toString("UTF-8"));cards=ReadingCards.load(activity);selected=0;refreshPicker();render();android.widget.Toast.makeText(activity,"استُوردت "+count+" بطاقات بخطها ومواضعها؛ حُفظت نسخة من إعداداتك السابقة",android.widget.Toast.LENGTH_LONG).show();}catch(Exception e){android.widget.Toast.makeText(activity,"تعذر استيراد التخطيط؛ استخدم ملف تصدير مناطق القراءة من ويندوز",android.widget.Toast.LENGTH_LONG).show();}}
 private void installPreview(CardPreview preview){
  previewHost.removeAllViews();
  preview.setTag("selected-card-overlay");
  previewHost.addView(preview,new FrameLayout.LayoutParams(-1,-1));
  LinearLayout tools=new LinearLayout(activity);
  tools.setGravity(Gravity.CENTER);
  Button source=SecondaryUi.button(activity,tools,"مربع القراءة",false,()->{});
  Button output=SecondaryUi.button(activity,tools,"مربع الترجمة",false,()->{});
  source.setTag("edit-reading-box");output.setTag("edit-translation-box");
  final boolean separate=!LabelPlacement.applies(card().optString("kind"))&&!"tip".equals(card().optString("kind"));
  source.setContentDescription("مربع القراءة، إطار متصل فوق النص الأصلي");
  output.setContentDescription("مربع الترجمة، إطار متقطع لموضع عرض الترجمة");
  Runnable selection=()->{
   preview.output=editingOutput&&separate;
   markBox(source,!preview.output);markBox(output,preview.output);
   preview.invalidate();
  };
  source.setOnClickListener(v->{editingOutput=false;selection.run();});
  output.setOnClickListener(v->{editingOutput=true;selection.run();});
  for(Button button:new Button[]{source,output})button.setLayoutParams(new LinearLayout.LayoutParams(0,Ui.dp(activity,48),1));
  output.setVisibility(separate?View.VISIBLE:View.GONE);
  selection.run();
  previewHost.addView(tools,new FrameLayout.LayoutParams(-1,-2,Gravity.BOTTOM));
  FrameLayout.LayoutParams picture=(FrameLayout.LayoutParams)preview.getLayoutParams();
  picture.bottomMargin=Ui.dp(activity,48);
  preview.setLayoutParams(picture);
 }
 private void markBox(Button button,boolean selected){
  button.setSelected(selected);
  button.setBackground(HomeDashboard.tap(activity,selected?0xff1b3e43:0xff172b3b,
    selected?0xff417569:HomeDashboard.EDGE,12));
  button.setTextColor(selected?0xffcef5e8:Ui.TEXT);
 }
 private void placePreview(){
  int width=((View)previewHost.getParent()).getWidth();
  int available=((View)previewHost.getParent()).getHeight();
  if(width<=0)width=activity.getResources().getDisplayMetrics().widthPixels;
  if(available<=0)available=activity.getResources().getDisplayMetrics().heightPixels;
  int compact=Math.min(width*9/16+Ui.dp(activity,48),available*55/100);
  settings.setVisibility(expanded?View.GONE:View.VISIBLE);
  LinearLayout.LayoutParams old=(LinearLayout.LayoutParams)previewHost.getLayoutParams();
  int height=expanded?0:compact;float weight=expanded?1:0;
  if(old.height!=height||old.weight!=weight)
   previewHost.setLayoutParams(new LinearLayout.LayoutParams(-1,height,weight));
  expand.setText(expanded?"تصغير":"تكبير");
 }
 private void put(JSONObject object,String key,Object value){
  if(loading)return;
  try{object.put(key,value);}catch(JSONException ignored){}
 }
 @Override protected void onAttachedToWindow(){super.onAttachedToWindow();statusHandler.post(statusRefresh);}
 @Override protected void onDetachedFromWindow(){statusHandler.removeCallbacks(statusRefresh);super.onDetachedFromWindow();}
}
