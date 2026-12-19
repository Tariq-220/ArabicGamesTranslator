// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.os.Bundle;import android.widget.*;
/** Secondary tools have one destination instead of a second copy of Home's controls. */
public final class MoreActivity extends Activity {
 @Override public void onCreate(Bundle state){LiveTools.theme(this);super.onCreate(state);LinearLayout root=Ui.column(this);root.setPadding(Ui.dp(this,16),Ui.dp(this,12),Ui.dp(this,16),Ui.dp(this,16));root.setBackgroundColor(Ui.BG);root.addView(Ui.text(this,"المزيد",25));
  LinearLayout reading=Ui.card(this,root,"مناطق القراءة");
  row(reading,"تعديل البطاقات والمناطق",ReadingCardsActivity.class);
  row(reading,"توقيت القراءة والظهور",TimingActivity.class);
  LinearLayout tools=Ui.card(this,root,"السجل والأدوات");
  row(tools,"سجل الترجمة والتصحيحات",HistoryActivity.class);
  if(AiPreferences.NATIVE.equals(AiPreferences.provider(this)))row(tools,"إدارة النماذج المحلية",LocalModelsActivity.class);
  LinearLayout app=Ui.card(this,root,"التطبيق · "+Ui.version(this));Ui.button(this,app,"التحديثات",false,()->LiveTools.navigate(this,dev.arabicgames.update.UpdateActivity.class));
  ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);
 }
 private void row(LinearLayout root,String label,Class<? extends Activity> target){Ui.button(this,root,label+"  ›",false,()->LiveTools.navigate(this,target));}
}
