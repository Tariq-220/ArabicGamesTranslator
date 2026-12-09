// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.os.Bundle;import android.widget.*;
public final class TimingActivity extends Activity {
 private SeekBar frame,settle,age;
 @Override public void onCreate(Bundle saved){LiveTools.theme(this);super.onCreate(saved);LinearLayout root=Ui.column(this);root.setBackgroundColor(Ui.BG);root.setPadding(20,20,20,20);root.addView(Ui.text(this,"التوقيت والسرعة",24));root.addView(Ui.text(this,"الفاصل الأقل يقرأ الحوار أسرع لكنه يستهلك طاقة أكثر. الاستقرار الأقل يقلل الانتظار وقد يلتقط كلمات ناقصة. هذه الخيارات لا تسرّع حساب النموذج نفسه. حد عمر السطر يمنع عرض ترجمة قديمة؛ ليس تأخيرًا نضيفه للترجمة.",16));
 android.content.SharedPreferences shared=getSharedPreferences("reading",0);root.addView(Ui.text(this,"ضوابط القراءة المشتركة — DeepL وباقي المحركات",19));
 ReadingCardsActivity.number(root,"صور القراءة في الثانية",shared.getInt("captureFps",12),1,60,1,v->shared.edit().putInt("captureFps",v).apply());
 ReadingCardsActivity.number(root,"صور المعاينة في الثانية · مستقلة عن القراءة",shared.getInt("previewFps",10),1,60,1,v->shared.edit().putInt("previewFps",v).apply());
 ReadingCardsActivity.number(root,"انتظار استقرار النص · ms",shared.getInt("settleMs",120),0,1000,10,v->shared.edit().putInt("settleMs",v).apply());
 ReadingCardsActivity.number(root,"تأكيد اختفاء النص الأصلي · ms",shared.getInt("goneMs",800),50,5000,50,v->shared.edit().putInt("goneMs",v).apply());
 ReadingCardsActivity.number(root,"فاصل موحد لمناطق القراءة · ms",ReadingOptions.areaMs(this,450),16,2000,16,v->shared.edit().putInt("areaReadMs",v).apply());
 Ui.button(this,root,"استخدم فاصل كل بطاقة بدل الموحد",false,()->{shared.edit().remove("areaReadMs").apply();Status.message="كل بطاقة تستخدم فاصلها المحفوظ.";});
 Switch only=new Switch(this);only.setText("ترجمة الحوار فقط");only.setTextColor(Ui.TEXT);only.setChecked(ReadingOptions.onlyDialogue(this));only.setOnCheckedChangeListener((b,on)->{shared.edit().putBoolean("onlyDialogueCards",on).apply();CaptureService.readingChanged();});root.addView(only);
 Switch lock=new Switch(this);lock.setText("متابعة بث Xbox عند قفل الجوال إذا استمر الفيديو");lock.setTextColor(Ui.TEXT);lock.setChecked(shared.getBoolean("screenOffXbox",false));lock.setOnCheckedChangeListener((b,on)->shared.edit().putBoolean("screenOffXbox",on).apply());root.addView(lock);
 android.widget.Switch fast=new android.widget.Switch(this);fast.setText("تحسين سرعة ظهور الترجمة");fast.setTextColor(Ui.TEXT);fast.setChecked(shared.getBoolean("fastMode",false));fast.setOnCheckedChangeListener((b,on)->shared.edit().putBoolean("fastMode",on).apply());root.addView(fast);
 root.addView(Ui.text(this,"ضوابط النموذج المحلي",19));
 frame=slider(root,"فاصل قراءة الفيديو",100,600,LocalTiming.interval(this));settle=slider(root,"انتظار استقرار النص",0,400,LocalTiming.settle(this));age=slider(root,"أقصى عمر للسطر قبل تجاهل عرضه",1000,6000,LocalTiming.maxAge(this));
 Ui.button(this,root,"سريع — ابدأ بهذا",true,()->preset(150,80,4500));Ui.button(this,root,"أسرع قراءة — استهلاك أعلى",false,()->preset(100,0,4500));Ui.button(this,root,"اقتصادي — طاقة وحرارة أقل",false,()->preset(350,180,4500));Ui.button(this,root,"حفظ وتطبيق",true,()->{LocalTiming.save(this,frame.getProgress()+100,settle.getProgress(),age.getProgress()+1000);Status.message="تم تطبيق إعدادات القراءة المحلية.";finish();});Ui.button(this,root,"رجوع",false,this::finish);ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);}
 private void preset(int f,int s,int a){frame.setProgress(f-100);settle.setProgress(s);age.setProgress(a-1000);}
 private SeekBar slider(LinearLayout root,String name,int min,int max,int value){SeekBar bar=new SeekBar(this);bar.setMax(max-min);bar.setProgress(value-min);EditText input=ReadingCardsActivity.number(root,name+" · ms",value,min,max,max>1000?100:10,v->bar.setProgress(v-min));bar.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener(){public void onStartTrackingTouch(SeekBar b){}public void onStopTrackingTouch(SeekBar b){}public void onProgressChanged(SeekBar b,int v,boolean user){String n=Integer.toString(v+min);if(!input.getText().toString().equals(n))input.setText(n);}});bar.setVisibility(android.view.View.GONE);root.addView(bar);return bar;}
}
