// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.os.Bundle;import android.widget.*;
/** Secondary tools have one destination instead of a second copy of Home's controls. */
public final class MoreActivity extends Activity {
 @Override public void onCreate(Bundle state){LiveTools.theme(this);super.onCreate(state);LinearLayout root=Ui.column(this);root.setPadding(Ui.dp(this,16),Ui.dp(this,12),Ui.dp(this,16),Ui.dp(this,16));root.setBackgroundColor(Ui.BG);root.addView(Ui.text(this,"المزيد",25));
  LinearLayout reading=Ui.card(this,root,"القراءة والعرض");row(reading,"مناطق القراءة والبطاقات",ReadingCardsActivity.class);row(reading,"التوقيت وتحسين السرعة",TimingActivity.class);
  LinearLayout engine=Ui.card(this,root,"الترجمة");row(engine,"المحرك واللغة",AiSettingsActivity.class);row(engine,"النماذج المحلية",LocalModelsActivity.class);row(engine,"السجل والتصحيحات",HistoryActivity.class);
  LinearLayout connection=Ui.card(this,root,"الاتصال");row(connection,"ربط الشاشة واختبار العربية",SecondScreenActivity.class);row(connection,"مصادر اللعبة",SourcePathsActivity.class);
  LinearLayout app=Ui.card(this,root,"التطبيق · "+Ui.version(this));Ui.button(this,app,"التحديثات",false,()->LiveTools.navigate(this,dev.arabicgames.update.UpdateActivity.class));Ui.button(this,app,"حزم الملفات ومشاركة شاشة خارجية",false,()->{android.content.Intent intent=new android.content.Intent(this,MainActivity.class).putExtra("advanced-tools",true);if(LiveTools.player()!=null)intent.putExtra(LiveTools.PANEL,true);startActivity(intent);});
  ScrollView scroll=new ScrollView(this);scroll.addView(root);Ui.page(this,scroll);
 }
 private void row(LinearLayout root,String label,Class<? extends Activity> target){Ui.button(this,root,label+"  ›",false,()->LiveTools.navigate(this,target));}
}
