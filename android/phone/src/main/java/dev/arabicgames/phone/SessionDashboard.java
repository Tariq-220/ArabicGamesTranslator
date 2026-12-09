// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.view.*;import android.widget.*;
/** One live player above scrollable controls; opening a tool never creates another player. */
final class SessionDashboard {
 private final LinearLayout root;private final LinearLayout options;private final FrameLayout player;private final ScrollView controls;private final View navigation;private final Button expand;private View connection;private View transport;private int compactHeight;private final Activity activity;private boolean full;
 SessionDashboard(Activity a,LinearLayout root,FrameLayout player){
  this.activity=a;this.root=root;this.player=player;player.setTag("live-player");android.util.DisplayMetrics m=a.getResources().getDisplayMetrics();compactHeight=Math.max(Ui.dp(a,100),Math.min((int)(m.heightPixels*.36),(int)(m.widthPixels*9d/16)));
  root.removeView(player);root.addView(player,Math.min(1,root.getChildCount()),new LinearLayout.LayoutParams(-1,compactHeight));
  expand=new Button(a);expand.setText("⛶");expand.setContentDescription("تكبير أو تصغير معاينة اللعبة");expand.setTag("expand-player");expand.setTextColor(Ui.TEXT);expand.setBackground(Ui.background(a,0xc0183c50));FrameLayout.LayoutParams ep=new FrameLayout.LayoutParams(Ui.dp(a,48),Ui.dp(a,48),Gravity.TOP|Gravity.LEFT);ep.setMargins(Ui.dp(a,8),Ui.dp(a,8),0,0);player.addView(expand,ep);expand.setElevation(Ui.dp(a,6));
  options=Ui.column(a);options.setPadding(Ui.dp(a,14),0,Ui.dp(a,14),Ui.dp(a,12));
  for(int i=root.getChildCount()-1;i>=0;i--){View child=root.getChildAt(i);if(child instanceof ConnectionBar){connection=child;root.removeViewAt(i);root.addView(child,Math.min(1,root.getChildCount()),new LinearLayout.LayoutParams(-1,-2));}}
  transport=root.findViewWithTag("session-transport");
  row(a,options,"المترجم  ›  "+AiPreferences.label(AiPreferences.provider(a))+" · العربية",AiSettingsActivity.class);
  row(a,options,"مناطق القراءة والبطاقات  ›",ReadingCardsActivity.class);

  controls=new ScrollView(a);controls.setTag("session-controls");controls.setFillViewport(false);controls.addView(options);root.addView(controls,new LinearLayout.LayoutParams(-1,0,1));
  navigation=BottomNavigation.create(a);root.addView(navigation);
  expand.setOnClickListener(v->{
   full=!full;
   if(a instanceof XboxActivity xbox)xbox.setWideMode(full);
   layout();
  });
 }
 private void row(Activity a,LinearLayout parent,String title,Class<? extends Activity> page){
  Ui.button(a,parent,title,false,()->{
   if(page==ReadingCardsActivity.class&&a instanceof XboxActivity xbox)xbox.editCards();
   else LiveTools.open(a,page);
  });
 }
 private void nav(Activity a,LinearLayout bar,String title,Class<? extends Activity> page){Button b=Ui.button(a,bar,title,false,()->LiveTools.open(a,page));b.setTextSize(12);b.setPadding(0,0,0,0);b.setLayoutParams(new LinearLayout.LayoutParams(0,Ui.dp(a,48),1));}
 void status(TextView view){view.setMaxLines(1);view.setEllipsize(android.text.TextUtils.TruncateAt.END);options.addView(view,0);}
 void reflow(){android.util.DisplayMetrics m=activity.getResources().getDisplayMetrics();compactHeight=Math.max(Ui.dp(activity,100),Math.min((int)(m.heightPixels*.36),(int)(m.widthPixels*9d/16)));layout();}
 void compact(){if(full){full=false;if(activity instanceof XboxActivity xbox)xbox.setWideMode(false);layout();}}
 boolean expanded(){return full;}
 private void layout(){expand.setText(full?"↙":"⛶");controls.setVisibility(full?View.GONE:View.VISIBLE);navigation.setVisibility(full?View.GONE:View.VISIBLE);if(connection!=null)connection.setVisibility(full?View.GONE:View.VISIBLE);if(transport!=null)transport.setVisibility(full?View.GONE:View.VISIBLE);player.setLayoutParams(full?new LinearLayout.LayoutParams(-1,0,1):new LinearLayout.LayoutParams(-1,compactHeight));}
}
