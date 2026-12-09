// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;import android.os.Bundle;import android.graphics.Color;import android.graphics.drawable.GradientDrawable;import android.text.InputType;import android.view.*;import android.widget.*;import org.json.*;
/** One selected card, independent input/output percentages, numeric controls and a personal restore point. */
public final class ReadingCardsActivity extends Activity {
 static volatile boolean previewActive;
 private FrameLayout previewHost;private ScrollView settings;private Button expand;private boolean expanded;
 private TextView diagnostics;private final android.os.Handler statusHandler=new android.os.Handler(android.os.Looper.getMainLooper());private final Runnable statusRefresh=new Runnable(){public void run(){if(diagnostics!=null&&card()!=null)diagnostics.setText(CardDiagnostics.summary(card().optString("id")));statusHandler.postDelayed(this,700);}};
 private JSONArray cards;private int selected;private LinearLayout root,detail;private Spinner picker;private boolean loading,editingOutput;
 @Override public void onCreate(Bundle state){setTheme(R.style.LiveCardEditor);super.onCreate(state);previewActive=true;cards=ReadingCards.load(this);root=Ui.column(this);root.setBackgroundColor(Ui.BG);root.setPadding(Ui.dp(this,12),Ui.dp(this,8),Ui.dp(this,12),Ui.dp(this,8));
  LinearLayout shell=Ui.column(this);shell.setBackgroundColor(Ui.BG);
  LinearLayout bar=new LinearLayout(this);bar.setGravity(Gravity.CENTER_VERTICAL);
  var title=Ui.text(this,"مناطق القراءة",19);bar.addView(title,new LinearLayout.LayoutParams(0,-2,1));
  expand=Ui.button(this,bar,"تكبير",false,()->{expanded=!expanded;placePreview();});
  expand.setTag("expand-card-preview");
  expand.setLayoutParams(new LinearLayout.LayoutParams(-2,Ui.dp(this,48)));
  Button back=Ui.button(this,bar,"البث",false,this::finish);
  back.setLayoutParams(new LinearLayout.LayoutParams(-2,Ui.dp(this,48)));
  shell.addView(bar);
  previewHost=new FrameLayout(this);previewHost.setTag("card-preview-host");shell.addView(previewHost);
  settings=new ScrollView(this);settings.setTag("card-settings");settings.addView(root);
  shell.addView(settings,new LinearLayout.LayoutParams(-1,0,1));
  PhoneInsets.fit(shell);setContentView(shell);
  LinearLayout imports=Ui.fold(this,root,"استيراد أو استعادة تخطيط");
  Ui.button(this,imports,"استيراد تخطيط ويندوز واعتماده",false,()->{android.content.Intent file=new android.content.Intent(android.content.Intent.ACTION_OPEN_DOCUMENT).setType("application/json").addCategory(android.content.Intent.CATEGORY_OPENABLE);try{startActivityForResult(file,906);}catch(android.content.ActivityNotFoundException e){android.widget.Toast.makeText(this,"لا يوجد منتقي ملفات",android.widget.Toast.LENGTH_LONG).show();}});
  Ui.button(this,imports,"اعتماد إعدادات Dex الأساسية من ويندوز",false,()->{try{String previous=ReadingCards.load(this).toString();getSharedPreferences("reading",0).edit().putString("cards-before-dex-manual",previous).apply();cards=WindowsLayout.approved(this);ReadingCards.baseline(this,cards);ReadingCards.save(this,cards);selected=0;refreshPicker();render();Toast.makeText(this,"اعتُمد تخطيط ويندوز؛ حُفظ التخطيط السابق",Toast.LENGTH_SHORT).show();}catch(JSONException e){Toast.makeText(this,"تعذر قراءة التخطيط الأساسي",Toast.LENGTH_SHORT).show();}});
  picker=new Spinner(this);refreshPicker();root.addView(picker);picker.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){public void onNothingSelected(android.widget.AdapterView<?> a){}public void onItemSelected(android.widget.AdapterView<?> a,View v,int i,long id){if(selected!=i)editingOutput=false;selected=i;render();}});
  detail=Ui.column(this);root.addView(detail);
  render();placePreview();
  shell.addOnLayoutChangeListener((view,l,t,r,b,ol,ot,or,ob)->{if(r-l!=or-ol||b-t!=ob-ot)placePreview();});
 }
 private JSONObject card(){return cards.optJSONObject(Math.min(selected,Math.max(0,cards.length()-1)));}
 private void refreshPicker(){String[] labels=new String[cards.length()];for(int i=0;i<labels.length;i++)labels[i]=(i+1)+" · "+cards.optJSONObject(i).optString("name");picker.setAdapter(new ArrayAdapter<String>(this,android.R.layout.simple_spinner_dropdown_item,labels){@Override public View getView(int position,View convert,ViewGroup parent){View view=super.getView(position,convert,parent);if(view instanceof TextView)((TextView)view).setTextColor(ReadingCards.COLORS[position%ReadingCards.COLORS.length]);return view;}});picker.setSelection(Math.min(selected,cards.length()-1));}
 private void render(){if(detail==null||card()==null)return;loading=true;detail.removeAllViews();JSONObject c=card();int color=ReadingCards.COLORS[selected%ReadingCards.COLORS.length];GradientDrawable border=Ui.background(this,Ui.CARD);border.setStroke(Ui.dp(this,2),color);detail.setBackground(border);detail.setPadding(12,12,12,12);
  TextView name=Ui.text(this,"البطاقة المحددة: "+c.optString("name"),18);name.setTextColor(color);detail.addView(name);diagnostics=Ui.text(this,CardDiagnostics.summary(c.optString("id")),13);diagnostics.setTag("card-diagnostics");detail.addView(diagnostics);Switch enabled=new Switch(this);enabled.setText("dialogue".equals(c.optString("kind"))?"الحوار مفعّل · التوقيت من ضوابط القراءة":"تفعيل هذه البطاقة فقط");enabled.setTextColor(Ui.TEXT);enabled.setChecked("dialogue".equals(c.optString("kind"))||c.optBoolean("enabled"));enabled.setEnabled(!"dialogue".equals(c.optString("kind")));enabled.setOnCheckedChangeListener((b,on)->put(c,"enabled",on));detail.addView(enabled);
  CardPreview preview=new CardPreview(this,c,color,()->{ReadingCards.save(this,cards);render();});preview.output=editingOutput;installPreview(preview);
  if("map".equals(c.optString("kind")))MapCardPolicy.picker(this,detail,c,()->ReadingCards.save(this,cards));
  boolean labels=LabelPlacement.applies(c.optString("kind"));
  geometry(c,"source","① من أين نقرأ؟ · النسب المئوية");if(!labels){geometry(c,"output","② حجم وموضع مربع الترجمة · النسب المئوية");
  LinearLayout resize=new LinearLayout(this);Ui.button(this,resize,"تكبير مربع الترجمة +",false,()->{ReadingCards.resizeOutput(c,1.2);render();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));Ui.button(this,resize,"تصغير −",false,()->{ReadingCards.resizeOutput(c,1/1.2);render();}).setLayoutParams(new LinearLayout.LayoutParams(0,-2,1));detail.addView(resize);}
  if("dialogue".equals(c.optString("kind"))){Switch recovery=new Switch(this);recovery.setText("استعادة الحوار تلقائيًا إذا خرج عن المربع");recovery.setTextColor(Ui.TEXT);recovery.setChecked(getSharedPreferences("reading",0).getBoolean("dialogueRecovery",true));recovery.setOnCheckedChangeListener((b,on)->{getSharedPreferences("reading",0).edit().putBoolean("dialogueRecovery",on).apply();CaptureService.readingChanged();});detail.addView(recovery);}if("dialogue".equals(c.optString("kind")))Ui.button(this,detail,"توقيت الحوار وتحسين السرعة  ›",false,()->LiveTools.navigate(this,TimingActivity.class));
  LinearLayout shape=Ui.fold(this,detail,"الشكل والخط  ▾");shape.setVisibility(View.VISIBLE);LinearLayout timing=Ui.fold(this,detail,"توقيت هذه البطاقة  ▾");LinearLayout advanced=labels?null:Ui.fold(this,detail,"خيارات الإطار المتقدمة  ▾");
  Spinner fonts=new Spinner(this);String[] fontIds={"noto","tajawal","cairo","changa","lalezar"};fonts.setAdapter(new ArrayAdapter<String>(this,android.R.layout.simple_spinner_dropdown_item,new String[]{"Noto Sans Arabic · متوسط","Tajawal · واضح","Cairo","Changa","Lalezar"}));int choice=java.util.Arrays.asList(fontIds).indexOf(c.optString("font","noto"));fonts.setSelection(Math.max(0,choice));fonts.setOnItemSelectedListener(new android.widget.AdapterView.OnItemSelectedListener(){public void onNothingSelected(android.widget.AdapterView<?> p){}public void onItemSelected(android.widget.AdapterView<?> p,View v,int i,long id){put(c,"font",fontIds[i]);}});shape.addView(Ui.text(this,"خط البطاقة",16));shape.addView(fonts);
  if(labels)LabelPlacement.picker(this,shape,c,()->ReadingCards.save(this,cards));
  else {number(shape,"حجم الخط",c.optInt("fontSize",28),4,96,1,v->{put(c,"fontSize",v);put(c,"matchSize",false);});number(shape,"عتامة الخلفية %",c.optInt("background",72),0,100,5,v->put(c,"background",v));}number(timing,"فاصل قراءة البطاقة · ms",c.optInt("intervalMs",450),16,2000,16,v->put(c,"intervalMs",v));number(timing,"مدة بقاء البطاقة · ms",c.optInt("durationMs","phone".equals(c.optString("kind"))?8000:6500),1200,30000,100,v->put(c,"durationMs",v));number(timing,"تدرج الظهور · ms",c.optInt("fadeMs",100),0,300,10,v->put(c,"fadeMs",v));
  if("notification".equals(c.optString("kind")))number(timing,"مهلة قراءة التنبيه بعد اختفاء الأصل · ms",c.optInt("notificationHoldMs",1200),0,5000,100,v->put(c,"notificationHoldMs",v));
  if(!labels){Switch accent=new Switch(this);accent.setText("إطار فايس سيتي · حواف ملوّنة");accent.setTextColor(Ui.TEXT);accent.setChecked(c.optBoolean("accent"));accent.setOnCheckedChangeListener((b,on)->put(c,"accent",on));advanced.addView(accent);number(advanced,"شفافية الإطار %",c.optInt("accentOpacity",100),0,100,5,v->put(c,"accentOpacity",v));number(advanced,"قوة لون الإطار %",c.optInt("accentStrength",100),0,100,5,v->put(c,"accentStrength",v));}
  if("phone".equals(c.optString("kind"))){number(timing,"إخفاء الفقاعات بعد إغلاق جوال اللعبة · ms",c.optInt("phoneGoneMs",400),50,5000,50,v->put(c,"phoneGoneMs",v));Switch style=new Switch(this);style.setText("فقاعات عائمة فقط · إيقافه يعرض لوحة المحادثة");style.setTextColor(Ui.TEXT);style.setChecked("floating".equals(c.optString("phoneStyle")));style.setOnCheckedChangeListener((b,on)->put(c,"phoneStyle",on?"floating":"panel"));shape.addView(style);}
  Ui.button(this,detail,"إضافة منطقة قراءة ثانية بنفس التنسيق",false,()->{try{if(cards.length()>=16){Toast.makeText(this,"الحد 16 بطاقة",Toast.LENGTH_SHORT).show();return;}JSONObject extra=new JSONObject(c.toString());extra.put("id","extra-"+java.util.UUID.randomUUID()).put("name",c.optString("name")+" · منطقة إضافية");if("dialogue".equals(extra.optString("kind")))extra.put("kind","text");cards.put(extra);selected=cards.length()-1;refreshPicker();render();ReadingCards.save(this,cards);}catch(JSONException ignored){}});
  Ui.button(this,detail,"حفظ وتطبيق — البث مستمر",true,()->{ReadingCards.save(this,cards);Status.message="حُفظت بطاقات القراءة ومواضع العرض.";});
  Ui.button(this,detail,"استعادة إعداداتي الأساسية لهذه البطاقة",false,()->{JSONObject saved=ReadingCards.restore(this,c.optString("id"));if(saved!=null){try{cards.put(selected,saved);}catch(JSONException ignored){}render();ReadingCards.save(this,cards);}});
  Ui.button(this,detail,"اعتماد الإعدادات الحالية كأساسية",false,()->{ReadingCards.save(this,cards);ReadingCards.baseline(this,cards);Toast.makeText(this,"حُفظت إعداداتك الحالية للاستعادة",Toast.LENGTH_SHORT).show();});
  if(!"dialogue".equals(c.optString("kind")))Ui.button(this,detail,"حذف البطاقة المحددة",false,()->{cards.remove(selected);selected=Math.max(0,selected-1);refreshPicker();render();ReadingCards.save(this,cards);});
  Ui.button(this,detail,"إضافة بطاقة من القوالب",false,()->{try{JSONArray defaults=ReadingCards.defaults(this);String[] names=new String[defaults.length()-1];for(int i=1;i<defaults.length();i++)names[i-1]=defaults.getJSONObject(i).getString("name");new AlertDialog.Builder(this).setTitle("قوالب دون تكرار البطاقات").setItems(names,(d,i)->{try{JSONObject chosen=defaults.getJSONObject(i+1);for(int n=0;n<cards.length();n++)if(chosen.getString("id").equals(cards.getJSONObject(n).optString("id"))){selected=n;refreshPicker();render();return;}cards.put(chosen);selected=cards.length()-1;refreshPicker();render();}catch(JSONException ignored){}}).show();}catch(JSONException ignored){}});
  Ui.button(this,detail,"رجوع للبث",false,this::finish);loading=false;
 }
 private void geometry(JSONObject c,String key,String title){LinearLayout fields=Ui.fold(this,detail,title+"  ▾");float[] b=ReadingCards.bounds(c,key);String[] labels={"اليسار %","الأعلى %","العرض %","الارتفاع %"};for(int i=0;i<4;i++){final int index=i;numeric(fields,labels[i],b[i]*100,i<2?0:3,i<2?97:100,.1,true,value->{float[] current=ReadingCards.bounds(c,key);current[index]=(float)(value/100);current[0]=Math.max(0,Math.min(current[0],1-current[2]));current[1]=Math.max(0,Math.min(current[1],1-current[3]));try{c.put(key,ReadingCards.box(current[0],current[1],current[0]+current[2],current[1]+current[3]));}catch(JSONException ignored){}});}}
 interface Value{void apply(int value);}
 static EditText number(LinearLayout root,String title,int initial,int min,int max,int step,Value changed){return numeric(root,title,initial,min,max,step,false,v->changed.apply((int)Math.round(v)));}
 private static double parse(String text){StringBuilder value=new StringBuilder();for(char c:text.trim().toCharArray())value.append(Character.isDigit(c)?(char)('0'+Character.getNumericValue(c)):c=='٫'||c==','?'.':c);return Double.parseDouble(value.toString());}
 private static String format(double n,boolean decimal){return String.format(java.util.Locale.ROOT,decimal?"%.1f":"%.0f",n);}
 static EditText numeric(LinearLayout root,String title,double initial,double min,double max,double step,boolean decimal,java.util.function.DoubleConsumer changed){Activity a=(Activity)root.getContext();root.addView(Ui.text(a,title,14));LinearLayout row=new LinearLayout(a);row.setLayoutDirection(View.LAYOUT_DIRECTION_LTR);row.setGravity(Gravity.CENTER_VERTICAL);row.setPadding(0,Ui.dp(a,2),0,Ui.dp(a,10));EditText value=new EditText(a);value.setContentDescription(title);value.setTextColor(Ui.TEXT);value.setTextSize(16);value.setTypeface(CaptionVisual.font(a,"noto"));value.setTextDirection(View.TEXT_DIRECTION_LTR);value.setBackground(Ui.background(a,Ui.BG));value.setSelectAllOnFocus(true);value.setSingleLine();value.setGravity(Gravity.CENTER);value.setInputType(InputType.TYPE_CLASS_NUMBER|(decimal?InputType.TYPE_NUMBER_FLAG_DECIMAL:0));value.setText(format(initial,decimal));Runnable commit=()->{try{double n=Math.max(min,Math.min(max,parse(value.getText().toString())));if(!Double.isFinite(n))throw new NumberFormatException();value.setText(format(n,decimal));changed.accept(n);}catch(NumberFormatException e){value.setText(format(initial,decimal));}};
  Button minus=new Button(a),plus=new Button(a);minus.setText("−");plus.setText("+");for(Button stepper:new Button[]{minus,plus}){stepper.setTextColor(Ui.ACCENT);stepper.setTextSize(22);stepper.setPadding(0,0,0,0);stepper.setMinWidth(0);stepper.setMinimumWidth(0);stepper.setBackground(Ui.background(a,0xff254354));}minus.setContentDescription("تقليل "+title);plus.setContentDescription("زيادة "+title);minus.setOnClickListener(v->{try{value.setText(format(Math.max(min,parse(value.getText().toString())-step),decimal));commit.run();}catch(NumberFormatException e){commit.run();}});plus.setOnClickListener(v->{try{value.setText(format(Math.min(max,parse(value.getText().toString())+step),decimal));commit.run();}catch(NumberFormatException e){commit.run();}});
  value.addTextChangedListener(new android.text.TextWatcher(){public void beforeTextChanged(CharSequence s,int start,int count,int after){}public void onTextChanged(CharSequence text,int start,int before,int count){try{double n=parse(text.toString());if(Double.isFinite(n)&&n>=min&&n<=max)changed.accept(n);}catch(NumberFormatException ignored){}}public void afterTextChanged(android.text.Editable e){}});value.setOnFocusChangeListener((v,focus)->{if(!focus)commit.run();});row.addView(minus,new LinearLayout.LayoutParams(Ui.dp(a,52),Ui.dp(a,48)));LinearLayout.LayoutParams vp=new LinearLayout.LayoutParams(0,Ui.dp(a,48),1);vp.setMargins(Ui.dp(a,8),0,Ui.dp(a,8),0);row.addView(value,vp);row.addView(plus,new LinearLayout.LayoutParams(Ui.dp(a,52),Ui.dp(a,48)));root.addView(row);return value;
 }
 @Override protected void onActivityResult(int request,int result,android.content.Intent data){super.onActivityResult(request,result,data);if(request!=906||result!=RESULT_OK||data==null)return;try(java.io.InputStream in=getContentResolver().openInputStream(data.getData())){java.io.ByteArrayOutputStream out=new java.io.ByteArrayOutputStream();byte[] buffer=new byte[4096];int n;while((n=in.read(buffer))!=-1){if(out.size()+n>64000)throw new java.io.IOException();out.write(buffer,0,n);}int count=WindowsLayout.apply(this,out.toString("UTF-8"));cards=ReadingCards.load(this);selected=0;refreshPicker();render();android.widget.Toast.makeText(this,"استُوردت "+count+" بطاقات بخطها ومواضعها؛ حُفظت نسخة من إعداداتك السابقة",android.widget.Toast.LENGTH_LONG).show();}catch(Exception e){android.widget.Toast.makeText(this,"تعذر استيراد التخطيط؛ استخدم ملف تصدير مناطق القراءة من ويندوز",android.widget.Toast.LENGTH_LONG).show();}}
 @Override protected void onResume(){super.onResume();previewActive=true;getWindow().clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);getWindow().setLayout(-1,-1);statusHandler.removeCallbacks(statusRefresh);statusHandler.post(statusRefresh);}
 private void installPreview(CardPreview preview){
  previewHost.removeAllViews();
  preview.setTag("selected-card-overlay");
  previewHost.addView(preview,new FrameLayout.LayoutParams(-1,-1));
  LinearLayout tools=new LinearLayout(this);
  tools.setGravity(Gravity.CENTER);
  Button source=Ui.button(this,tools,"القراءة",false,()->{editingOutput=false;preview.output=false;preview.invalidate();});
  Button output=Ui.button(this,tools,"الظهور",false,()->{editingOutput=true;preview.output=true;preview.invalidate();});
  for(Button button:new Button[]{source,output})button.setLayoutParams(new LinearLayout.LayoutParams(0,Ui.dp(this,48),1));
  previewHost.addView(tools,new FrameLayout.LayoutParams(-1,-2,Gravity.BOTTOM));
  FrameLayout.LayoutParams picture=(FrameLayout.LayoutParams)preview.getLayoutParams();
  picture.bottomMargin=Ui.dp(this,48);
  preview.setLayoutParams(picture);
 }
 private void placePreview(){
  int width=((View)previewHost.getParent()).getWidth();
  int available=((View)previewHost.getParent()).getHeight();
  if(width<=0)width=getResources().getDisplayMetrics().widthPixels;
  if(available<=0)available=getResources().getDisplayMetrics().heightPixels;
  int compact=Math.min(width*9/16+Ui.dp(this,48),available*55/100);
  settings.setVisibility(expanded?View.GONE:View.VISIBLE);
  LinearLayout.LayoutParams old=(LinearLayout.LayoutParams)previewHost.getLayoutParams();
  int height=expanded?0:compact;float weight=expanded?1:0;
  if(old.height!=height||old.weight!=weight)
   previewHost.setLayoutParams(new LinearLayout.LayoutParams(-1,height,weight));
  expand.setText(expanded?"تصغير":"تكبير");
 }
 @Override protected void onPause(){previewActive=false;statusHandler.removeCallbacks(statusRefresh);super.onPause();}
 @Override public void onDestroy(){previewActive=false;super.onDestroy();}
 private void put(JSONObject object,String key,Object value){if(loading)return;try{object.put(key,value);}catch(JSONException ignored){}}
}
