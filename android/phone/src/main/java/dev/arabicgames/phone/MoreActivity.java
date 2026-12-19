// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.os.Bundle;import android.widget.*;
/** Secondary tools have one destination instead of a second copy of Home's controls. */
public final class MoreActivity extends Activity {
 @Override public void onCreate(Bundle state){LiveTools.theme(this);super.onCreate(state);LinearLayout root=Ui.column(this);root.setPadding(Ui.dp(this,16),Ui.dp(this,12),Ui.dp(this,16),Ui.dp(this,16));root.setBackgroundColor(Ui.BG);SecondaryUi.heading(this,root,"","المزيد");
  LinearLayout reading=SecondaryUi.card(this,root,"مناطق القراءة");
  row(reading,"تعديل البطاقات والمناطق","تحديد مكان قراءة النص ومكان عرض الترجمة",ReadingCardsActivity.class);
  row(reading,"توقيت القراءة والظهور","السرعة والثبات ومدة بقاء الترجمة",TimingActivity.class);
  LinearLayout tools=SecondaryUi.card(this,root,"السجل والأدوات");
  row(tools,"سجل الترجمة والتصحيحات","مراجعة الترجمات أو نقل السجل",HistoryActivity.class);
  if(AiPreferences.NATIVE.equals(AiPreferences.provider(this)))row(tools,"إدارة النماذج المحلية","تنزيل النموذج وفحص جاهزيته",LocalModelsActivity.class);
  LinearLayout app=SecondaryUi.card(this,root,"التطبيق · "+Ui.version(this));row(app,"التحديثات","فحص الإصدار أو البحث عن استعادة",dev.arabicgames.update.UpdateActivity.class);
  ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);
 }
 private void row(LinearLayout root,String label,String hint,Class<? extends Activity> target){
  LinearLayout item=Ui.column(this);
  item.setTag(target.getSimpleName()+"-entry");
  item.setPaddingRelative(Ui.dp(this,10),Ui.dp(this,7),Ui.dp(this,10),Ui.dp(this,7));
  item.setBackground(HomeDashboard.tap(this,0xff172b3b,HomeDashboard.EDGE,12));
  TextView title=HomeDashboard.label(this,label,14,Ui.TEXT,true);
  TextView subtitle=HomeDashboard.label(this,hint,12,HomeDashboard.SECONDARY,false);
  item.addView(title);item.addView(subtitle);
  item.setContentDescription(label+"، "+hint);
  item.setFocusable(true);
  item.setOnClickListener(v->LiveTools.navigate(this,target));
  LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=Ui.dp(this,6);root.addView(item,p);
 }
}
