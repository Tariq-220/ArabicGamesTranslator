// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.InsetDrawable;
import android.graphics.drawable.LayerDrawable;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.LinearLayout;

/** One fixed navigation strip for home, players and live settings. */
final class BottomNavigation {
 private static final String[] LABELS={"الرئيسية","المترجم","المصدر","العرض على","المزيد"};
 private static final int[] ICONS={R.drawable.nav_home,R.drawable.nav_translator,R.drawable.nav_source,R.drawable.nav_cast,R.drawable.nav_more};
 private static final Class<?>[] PAGES={MainActivity.class,AiSettingsActivity.class,SourcePathsActivity.class,SecondScreenActivity.class,MoreActivity.class};

 static LinearLayout create(Activity a){
  LinearLayout row=new LinearLayout(a);
  row.setTag("shared-bottom-nav");row.setGravity(Gravity.CENTER_VERTICAL);
  int side=Ui.dp(a,12);
  row.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);
  // Pre-blur the decorative glass once, not the player. No live blur or extra frames.
  Drawable texture=a.getDrawable(R.drawable.dex_nav_frost);
  GradientDrawable glaze=new GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM,
    new int[]{0x26c8fbe9,0x08112a3d,0x24102338});
  glaze.setCornerRadius(Ui.dp(a,21));glaze.setStroke(Math.max(1,Ui.dp(a,1)),0xff486675);
  Drawable tray=texture==null?glaze:new LayerDrawable(new Drawable[]{texture,glaze});
  row.setBackground(new InsetDrawable(tray,side,Ui.dp(a,4),side,Ui.dp(a,4)){
   @Override public int getMinimumHeight(){return 0;}
   @Override public int getMinimumWidth(){return 0;}
  });
  // The inset drawable supplies padding on some Android versions.
  row.setPaddingRelative(side+Ui.dp(a,4),Ui.dp(a,10),side+Ui.dp(a,4),Ui.dp(a,10));
  int selected=(a instanceof ReadingCardsActivity||a instanceof TimingActivity||a instanceof HistoryActivity||a instanceof LocalModelsActivity)?4:0;
  for(int n=0;n<PAGES.length;n++)if(a.getClass()==PAGES[n])selected=n;
  for(int i=0;i<LABELS.length;i++){
   final int index=i;
   final boolean current=selected==i;
   final int color=current?HomeDashboard.MINT:HomeDashboard.SECONDARY;
   Button b=new Button(a);
   b.setText(LABELS[i]);b.setAllCaps(false);b.setTextSize(11);b.setTextColor(color);
   b.setTypeface(CaptionVisual.font(a,"noto"),current?Typeface.BOLD:Typeface.NORMAL);
   b.setSelected(current);
   b.setMaxLines(2);b.setEllipsize(TextUtils.TruncateAt.END);
   b.setMinWidth(0);b.setMinimumWidth(0);
   b.setPadding(0,Ui.dp(a,5),0,Ui.dp(a,3));
   b.setBackground(HomeDashboard.tap(a,current?0xff244b4b:0x00000000,current?0xff497c74:0,15));
   Drawable icon=a.getDrawable(ICONS[i]);
   if(icon!=null){
    icon=icon.mutate();icon.setTint(color);icon.setBounds(0,0,Ui.dp(a,20),Ui.dp(a,20));
    b.setCompoundDrawables(null,icon,null,null);
   }
   b.setOnClickListener(v->{
    if(a.getClass()==PAGES[index])return;
    @SuppressWarnings("unchecked") Class<? extends Activity> page=(Class<? extends Activity>)PAGES[index];
    LiveTools.navigate(a,page);
   });
   LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,-2,1);
   p.setMarginStart(Ui.dp(a,2));p.setMarginEnd(Ui.dp(a,2));
   b.setMinimumHeight(Ui.dp(a,52));row.addView(b,p);
  }
  return row;
 }
 static void attach(Activity a){
  if(!a.getIntent().getBooleanExtra(LiveTools.PANEL,false)||a instanceof MainActivity)return;
  ViewGroup content=a.findViewById(android.R.id.content);
  if(content==null||content.getChildCount()!=1||content.findViewWithTag("shared-bottom-nav")!=null)return;
  View page=content.getChildAt(0);content.removeView(page);
  LinearLayout wrapper=Ui.column(a);wrapper.setBackgroundColor(Ui.BG);
  wrapper.addView(page,new LinearLayout.LayoutParams(-1,0,1));
  wrapper.addView(create(a));content.addView(wrapper,new ViewGroup.LayoutParams(-1,-1));
 }
}
