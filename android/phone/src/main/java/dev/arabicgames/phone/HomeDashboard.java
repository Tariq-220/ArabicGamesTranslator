// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;import android.content.*;import android.graphics.Bitmap;import android.view.*;import android.widget.*;
/** Compact VI-style ordering using our own branding and native controls. */
final class HomeDashboard {
 private final Activity activity;private final ImageView picture;private final TextView empty,engine,areas,state;private Button translator,sourceButton;private Bitmap shown;private String lastCards;
 HomeDashboard(Activity a,LinearLayout root){activity=a;root.removeAllViews();
  LinearLayout header=new LinearLayout(a);header.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);header.setGravity(Gravity.CENTER_VERTICAL);TextView title=Ui.text(a,"Dex",20);title.setGravity(Gravity.RIGHT);header.addView(title,new LinearLayout.LayoutParams(0,-2,1));TextView version=Ui.text(a,Ui.version(a),13);version.setTextDirection(View.TEXT_DIRECTION_LTR);version.setVisibility(View.GONE);header.addView(version);root.addView(header);
  Button game=Ui.button(a,root,AiPreferences.game(a),false,()->new AlertDialog.Builder(a).setTitle("اللعبة").setItems(new String[]{"GTA6","Red Dead Redemption 2","اسم آخر من إعدادات المحرك"},(d,i)->{if(i==2){LiveTools.navigate(a,AiSettingsActivity.class);return;}AiPreferences.selectGame(a,i==0?"GTA6":"Red Dead Redemption 2");CaptureService.translationChanged();}).show());game.setTag("game-profile");root.removeView(game);game.setMinWidth(0);game.setMinimumWidth(0);game.setTextSize(12);game.setMaxLines(1);game.setEllipsize(android.text.TextUtils.TruncateAt.END);header.addView(game,new LinearLayout.LayoutParams(0,Ui.dp(a,48),1));
  FrameLayout preview=new FrameLayout(a);preview.setTag("home-preview");preview.setBackground(Ui.background(a,0xff060f1b));picture=new ImageView(a);picture.setScaleType(ImageView.ScaleType.FIT_CENTER);preview.addView(picture,new FrameLayout.LayoutParams(-1,-1));empty=Ui.text(a,"لا توجد صورة بعد\nابدأ الترجمة لتظهر معاينة اللعبة هنا",17);empty.setGravity(Gravity.CENTER);preview.addView(empty,new FrameLayout.LayoutParams(-1,-1));Button expand=new Button(a);expand.setText("⛶");expand.setTextColor(Ui.TEXT);expand.setBackground(Ui.background(a,0xff19374a));expand.setContentDescription("فتح معاينة اللعبة");expand.setOnClickListener(v->launch());preview.addView(expand,new FrameLayout.LayoutParams(Ui.dp(a,48),Ui.dp(a,44),Gravity.TOP|Gravity.LEFT));root.addView(preview,new LinearLayout.LayoutParams(-1,Math.min(Ui.dp(a,230),(int)(a.getResources().getDisplayMetrics().heightPixels*.30))));if(a.getIntent().getBooleanExtra(LiveTools.PANEL,false))preview.setVisibility(View.GONE);
  state=Ui.text(a,"جاهز للترجمة",25);root.addView(state);
  Ui.button(a,root,"ابدأ الترجمة  ▶",true,this::launch);
  sourceButton=Ui.button(a,root,"المصدر  ›  Xbox / PlayStation",false,this::source);
  engine=Ui.text(a,"",16);translator=Ui.button(a,root,"المترجم  ›  العربية",false,()->LiveTools.navigate(a,AiSettingsActivity.class));engine.setVisibility(View.GONE);root.addView(engine);
  areas=Ui.text(a,"",13);Ui.button(a,root,"مناطق القراءة  ›  الحوار والجوال والتنبيهات",false,()->LiveTools.navigate(a,ReadingCardsActivity.class));root.addView(areas);

  Ui.button(a,root,"ربط شاشة العرض",false,()->LiveTools.navigate(a,SecondScreenActivity.class));
  Ui.button(a,root,"إعداد Dex",false,()->PhoneSetup.show(a));
 }
 private void source(){LiveTools.navigate(activity,SourcePathsActivity.class);}
 private void launch(){
  if(LiveTools.returnToPlayer(activity))return;
  SourcePathsActivity.launch(activity,SourcePathsActivity.selected(activity));
 }
 void refresh(){engine.setText(AiPreferences.label(AiPreferences.provider(activity))+" · العربية · "+AiPreferences.game(activity));translator.setText((AiPreferences.memoryOnly(activity)?"الترجمات المراجعة فقط":AiPreferences.label(AiPreferences.provider(activity)))+"  ›");sourceButton.setText("المصدر  ›  "+SourcePathsActivity.label(SourcePathsActivity.selected(activity)));String saved=activity.getSharedPreferences("reading",0).getString(ReadingCards.KEY,"");if(!saved.equals(lastCards)){lastCards=saved;int enabled=0;org.json.JSONArray cards=ReadingCards.load(activity);for(int i=0;i<cards.length();i++)if(cards.optJSONObject(i).optBoolean("enabled",false))enabled++;areas.setText(enabled+" مناطق مفعّلة · إعدادات مستقلة لكل بطاقة");}state.setText(Status.captureActive?"الترجمة تعمل":"جاهز للترجمة");Bitmap frame=PhoneVideoPreview.latest;if(frame!=null&&!frame.isRecycled()&&frame!=shown){picture.setImageBitmap(frame);shown=frame;empty.setVisibility(View.GONE);}}
}
