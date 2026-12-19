// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.app.AlertDialog;
import android.graphics.Bitmap;
import android.graphics.Typeface;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.content.res.ColorStateList;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import org.json.JSONArray;
import org.json.JSONObject;

/** Session launch and its four settings shortcuts; the saved reading profile remains the source of truth. */
final class HomeDashboard {
 static final int SURFACE = 0xff142434, EDGE = 0xff294253, INK = 0xff08201e;
 static final int MINT = 0xff87f8d7, SECONDARY = 0xffb4c8d7;
 private final Activity activity;
 private final ImageView picture;
 private final View waiting;
 private final TextView sourceValue, engineValue, areaValue, displayValue, state;
 private final Button game;
 private Bitmap shown;
 private String lastCards;
 private boolean lastActive;

 HomeDashboard(Activity a, LinearLayout root) {
  activity = a;
  LinearLayout header = row(a);
  ImageView mark = icon(a, R.drawable.app_icon, 0);
  LinearLayout.LayoutParams iconParams = new LinearLayout.LayoutParams(Ui.dp(a,44),Ui.dp(a,44));
  iconParams.setMarginEnd(Ui.dp(a,10));
  header.addView(mark,iconParams);
  LinearLayout brand = Ui.column(a);
  TextView dex = label(a,"DEX",20,Ui.TEXT,true);
  dex.setTextDirection(View.TEXT_DIRECTION_LTR);dex.setGravity(Gravity.RIGHT);dex.setTextAlignment(View.TEXT_ALIGNMENT_GRAVITY);
  brand.addView(dex);
  brand.addView(label(a,"مترجم الألعاب",12,SECONDARY,false));
  header.addView(brand,new LinearLayout.LayoutParams(0,-2,1));
  game = new Button(a);
  game.setTag("game-profile");
  configureControl(game);
  game.setTextSize(12);
  game.setTextColor(MINT);
  game.setMaxLines(1);
  game.setEllipsize(TextUtils.TruncateAt.END);
  game.setMaxWidth(Ui.dp(a,136));
  game.setPaddingRelative(Ui.dp(a,12),0,Ui.dp(a,12),0);
  game.setBackground(tap(a, SURFACE, EDGE, 15));
  game.setOnClickListener(v -> new AlertDialog.Builder(a).setTitle("اللعبة")
    .setItems(new String[]{"GTA6","Red Dead Redemption 2","اسم آخر من إعدادات المحرك"},(d,i)->{
     if(i==2){LiveTools.navigate(a,AiSettingsActivity.class);return;}
     AiPreferences.selectGame(a,i==0?"GTA6":"Red Dead Redemption 2");
     CaptureService.translationChanged();
     refresh();
    }).show());
  header.addView(game,new LinearLayout.LayoutParams(-2,Ui.dp(a,48)));
  add(a,root,header,0);

  FrameLayout preview = new FrameLayout(a);
  preview.setTag("home-preview");
  preview.setBackground(shape(a,SURFACE,EDGE,24));
  preview.setClipToOutline(true);
  ImageView art = icon(a,R.drawable.dex_home_grid,0);
  art.setScaleType(ImageView.ScaleType.CENTER_CROP);
  preview.addView(art,new FrameLayout.LayoutParams(-1,-1));
  picture = new ImageView(a);
  picture.setTag("home-live-frame");
  picture.setScaleType(ImageView.ScaleType.FIT_CENTER);
  preview.addView(picture,new FrameLayout.LayoutParams(-1,-1));
  FrameLayout cover = new FrameLayout(a);
  waiting = cover;
  LinearLayout waitingText = Ui.column(a);
  waitingText.setPaddingRelative(Ui.dp(a,18),0,Ui.dp(a,18),0);
  waitingText.addView(label(a,"معاينة اللعبة",22,Ui.TEXT,true));
  waitingText.addView(label(a,"تظهر صورة البث هنا",13,SECONDARY,false));
  FrameLayout.LayoutParams wp=new FrameLayout.LayoutParams(-1,-2,Gravity.BOTTOM|Gravity.END);
  wp.bottomMargin=Ui.dp(a,16);cover.addView(waitingText,wp);
  preview.addView(cover,new FrameLayout.LayoutParams(-1,-1));
  int h = Math.max(140,Math.min(214,a.getResources().getConfiguration().screenWidthDp * 51 / 100));
  LinearLayout.LayoutParams pp=new LinearLayout.LayoutParams(-1,Ui.dp(a,h));
  pp.topMargin=Ui.dp(a,16);
  root.addView(preview,pp);
  if(a.getIntent().getBooleanExtra(LiveTools.PANEL,false))preview.setVisibility(View.GONE);

  state=label(a,"◆  جاهز للترجمة",12,MINT,true);
  state.setTag("home-session-status");
  add(a,root,state,14);
  Button launch=new Button(a);
  configureControl(launch);
  launch.setText("ابدأ الترجمة  ▶");
  launch.setTextSize(17);
  launch.setTextColor(INK);
  launch.setTypeface(CaptionVisual.font(a,"noto"),Typeface.BOLD);
  launch.setBackground(launchSurface(a));
  launch.setOnClickListener(v -> {if(!LiveTools.returnToPlayer(a))SourcePathsActivity.launch(a,SourcePathsActivity.selected(a));});
  add(a,root,launch,4);

  add(a,root,label(a,"إعدادات الجلسة",16,Ui.TEXT,true),16);
  LinearLayout panel=Ui.column(a);
  panel.setBackground(shape(a,SURFACE,EDGE,18));
  panel.setClipToOutline(true);
  sourceValue=shortcut(a,panel,"مصدر اللعب",R.drawable.nav_source,SourcePathsActivity.class,false);
  engineValue=shortcut(a,panel,"المترجم",R.drawable.nav_translator,AiSettingsActivity.class,true);
  areaValue=shortcut(a,panel,"مناطق القراءة",R.drawable.nav_regions,ReadingCardsActivity.class,true);
  displayValue=shortcut(a,panel,"شاشة العرض",R.drawable.nav_cast,SecondScreenActivity.class,true);
  add(a,root,panel,7);
  LinearLayout setup=Ui.column(a);
  Ui.button(a,setup,"إعداد Dex",false,()->PhoneSetup.show(a));
  add(a,root,setup,4);
  refresh();
 }

 private static TextView shortcut(Activity a,LinearLayout parent,String title,int glyph,Class<? extends Activity> page,boolean divider) {
  if(divider){
   View line=new View(a);
   line.setBackgroundColor(EDGE);
   LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,Math.max(1,Ui.dp(a,1)));
   p.setMarginStart(Ui.dp(a,12));p.setMarginEnd(Ui.dp(a,12));parent.addView(line,p);
  }
  LinearLayout r=row(a);r.setMinimumHeight(Ui.dp(a,52));
  r.setPaddingRelative(Ui.dp(a,12),Ui.dp(a,6),Ui.dp(a,12),Ui.dp(a,6));
  r.setBackground(tap(a,SURFACE,0,0));
  r.setFocusable(true);
  r.setAccessibilityDelegate(new View.AccessibilityDelegate(){
   @Override public void onInitializeAccessibilityNodeInfo(View host,android.view.accessibility.AccessibilityNodeInfo info){
    super.onInitializeAccessibilityNodeInfo(host,info);info.setClassName(Button.class.getName());
   }
  });
  if(android.os.Build.VERSION.SDK_INT>=28)r.setScreenReaderFocusable(true);
  ImageView image=icon(a,glyph,MINT);
  LinearLayout.LayoutParams ip=new LinearLayout.LayoutParams(Ui.dp(a,20),Ui.dp(a,20));ip.setMarginEnd(Ui.dp(a,10));
  r.addView(image,ip);
  TextView name=label(a,title,14,Ui.TEXT,true);
  r.addView(name,new LinearLayout.LayoutParams(0,-2,1));
  TextView value=label(a,"",12,SECONDARY,false);
  value.setMaxLines(2);value.setEllipsize(TextUtils.TruncateAt.END);
  value.setGravity(Gravity.END);
  r.addView(value,new LinearLayout.LayoutParams(0,-2,1));
  TextView arrow=label(a,"‹",20,SECONDARY,false);
  arrow.setTextDirection(View.TEXT_DIRECTION_LTR);
  arrow.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
  LinearLayout.LayoutParams ar=new LinearLayout.LayoutParams(-2,-2);ar.setMarginStart(Ui.dp(a,8));r.addView(arrow,ar);
  r.setOnClickListener(v->LiveTools.navigate(a,page));parent.addView(r,new LinearLayout.LayoutParams(-1,-2));
  return value;
 }

 void refresh(){
  update(game,AiPreferences.game(activity)+"  ▾");
  update(engineValue,AiPreferences.memoryOnly(activity)?"الذاكرة فقط":AiPreferences.label(AiPreferences.provider(activity)));
  update(sourceValue,SourcePathsActivity.label(SourcePathsActivity.selected(activity)));
  int clients=Status.clients;
  update(displayValue,clients>0?clients==1?"متصلة":"متصلة ("+clients+")":"ربط شاشة");
  String saved=activity.getSharedPreferences("reading",0).getString(ReadingCards.KEY,"");
  if(!saved.equals(lastCards)){
   lastCards=saved;
   int enabled=0;
   JSONArray cards=ReadingCards.load(activity);
   for(int i=0;i<cards.length();i++){
    JSONObject card=cards.optJSONObject(i);
    if(card!=null&&card.optBoolean("enabled",false))enabled++;
   }
   update(areaValue,enabled+" مناطق مفعّلة");
  }
  boolean active=Status.captureActive;
  if(lastActive!=active){lastActive=active;update(state,active?"●  الترجمة تعمل":"◆  جاهز للترجمة");}
  if(picture.getParent() instanceof View preview&&preview.getVisibility()!=View.VISIBLE)return;
  Bitmap frame=PhoneVideoPreview.latest;
  if(frame!=null&&frame.isRecycled())frame=null;
  if(frame!=shown){
   shown=frame;
   if(frame==null)picture.setImageDrawable(null);else picture.setImageBitmap(frame);
   waiting.setVisibility(frame==null?View.VISIBLE:View.GONE);
  }
 }
 private static void update(TextView view,String text){if(!text.contentEquals(view.getText()))view.setText(text);}
 static TextView label(Activity a,String title,int size,int color,boolean bold){
  TextView t=Ui.text(a,title,size);
  t.setPadding(0,0,0,0);t.setTextColor(color);
  t.setTypeface(CaptionVisual.font(a,"noto"),bold?Typeface.BOLD:Typeface.NORMAL);
  return t;
 }
 static GradientDrawable shape(Activity a,int fill,int border,int radius){
  GradientDrawable d=new GradientDrawable();
  d.setCornerRadius(Ui.dp(a,radius));d.setColor(fill);
  if(border!=0)d.setStroke(Math.max(1,Ui.dp(a,1)),border);
  return d;
 }
 private static RippleDrawable launchSurface(Activity a){
  GradientDrawable gloss=new GradientDrawable(GradientDrawable.Orientation.TL_BR,
    new int[]{0xffb8ffe8,0xff87f8d7,0xff55ddc9});
  gloss.setCornerRadius(Ui.dp(a,18));
  gloss.setStroke(Math.max(1,Ui.dp(a,1)),0xffc9fff1);
  return new RippleDrawable(ColorStateList.valueOf(0x4208201e),gloss,shape(a,-1,0,18));
 }
 static RippleDrawable tap(Activity a,int fill,int border,int radius){
  return new RippleDrawable(ColorStateList.valueOf(fill==MINT?0x3008201e:0x3087f8d7),
    shape(a,fill,border,radius),radius==0?new ColorDrawable(-1):shape(a,-1,0,radius));
 }
 private static LinearLayout row(Activity a){
  LinearLayout row=new LinearLayout(a);row.setGravity(Gravity.CENTER_VERTICAL);row.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);return row;
 }
 private static void configureControl(Button b){
  b.setAllCaps(false);b.setMinWidth(0);b.setMinimumWidth(0);
  b.setMinHeight(Ui.dp(b.getContext(),52));
  b.setTypeface(CaptionVisual.font(b.getContext(),"noto"));
 }
 private static ImageView icon(Activity a,int resource,int tint){
  ImageView v=new ImageView(a);v.setImageResource(resource);
  if(tint!=0)v.setColorFilter(tint);
  v.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);return v;
 }
 private static void add(Activity a,LinearLayout parent,View child,int top){
  LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=Ui.dp(a,top);parent.addView(child,p);
 }
}
