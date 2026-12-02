// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.Context;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.view.*;
import android.widget.*;
final class Ui {
 static final int BG=Color.rgb(11,21,36),CARD=Color.rgb(24,43,61),TEXT=0xfff4f7fa,MUTED=0xffa9b8ca,ACCENT=0xff46dfcd;
 static String version(Context c){try{return c.getPackageManager().getPackageInfo(c.getPackageName(),0).versionName;}catch(android.content.pm.PackageManager.NameNotFoundException e){return "";}}
 static void fitVideoLayer(FrameLayout player,View overlay){player.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob)->{int availableW=Math.max(1,r-l),availableH=Math.max(1,b-t);android.graphics.Bitmap frame=PhoneVideoPreview.latest;double aspect=frame==null?16d/9:frame.getWidth()/(double)frame.getHeight();int w=Math.min(availableW,(int)(availableH*aspect)),h=Math.min(availableH,(int)(w/aspect));ViewGroup.LayoutParams before=overlay.getLayoutParams();if(before instanceof FrameLayout.LayoutParams&&before.width==w&&before.height==h&&((FrameLayout.LayoutParams)before).gravity==Gravity.CENTER)return;FrameLayout.LayoutParams p=new FrameLayout.LayoutParams(w,h,Gravity.CENTER);overlay.setLayoutParams(p);});}
 static void fallbackCaption(FrameLayout player,TextView label,Context c){
  org.json.JSONObject card=ReadingCards.dialogue(c);int vw=player.getWidth(),vh=player.getHeight();if(vw<1||vh<1)return;double aspect=16d/9;android.graphics.Bitmap f=PhoneVideoPreview.latest;if(f!=null&&!f.isRecycled())aspect=f.getWidth()/(double)f.getHeight();int w=Math.min(vw,(int)(vh*aspect)),h=Math.min(vh,(int)(w/aspect));
  String signature=card.toString()+w+":"+h+":"+label.getText();if(signature.equals(label.getTag()))return;label.setTag(signature);float[] box=ReadingCards.bounds(card,"output");org.json.JSONObject appearance=new org.json.JSONObject();try{appearance.put("font",card.optString("font","tajawal")).put("backdrop",card.optString("backdrop","game")).put("align",card.optString("align","center"));}catch(org.json.JSONException ignored){}
  FrameLayout.LayoutParams placement=CaptionVisual.placeText(label,appearance,card.optInt("background",72),card.optInt("fontSize",28),w,h,box[0],box[1],box[0]+box[2],box[1]+box[3],false);placement.leftMargin+=(vw-w)/2;placement.topMargin+=(vh-h)/2;label.setLayoutParams(placement);

 }
 static void page(android.app.Activity activity,View page){LinearLayout dock=column(activity);dock.setBackgroundColor(BG);dock.addView(page,new LinearLayout.LayoutParams(-1,0,1));dock.addView(BottomNavigation.create(activity));PhoneInsets.fit(dock);activity.setContentView(dock);}
 static int dp(Context c,int n){return Math.round(n*c.getResources().getDisplayMetrics().density);}
 static LinearLayout column(Context c){LinearLayout l=new LinearLayout(c);l.setOrientation(LinearLayout.VERTICAL);l.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);return l;}
 static TextView text(Context c,String t,int sp){TextView v=new TextView(c);v.setText(t);v.setTypeface(CaptionVisual.font(c,"noto"));v.setTextColor(TEXT);v.setTextSize(sp);v.setPadding(0,dp(c,4),0,dp(c,4));v.setLineSpacing(dp(c,2),1);return v;}
 static GradientDrawable background(Context c,int color){GradientDrawable d=new GradientDrawable();d.setColor(color);d.setCornerRadius(dp(c,14));return d;}
 static LinearLayout card(Context c,LinearLayout parent,String title){LinearLayout l=column(c);l.setPadding(dp(c,16),dp(c,12),dp(c,16),dp(c,12));l.setBackground(background(c,CARD));LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.bottomMargin=dp(c,12);parent.addView(l,p);if(title!=null){TextView label=text(c,title,17);label.setTypeface(CaptionVisual.font(c,"noto"),Typeface.BOLD);l.addView(label);}return l;}
 static LinearLayout fold(Context c,LinearLayout parent,String label){LinearLayout content=column(c);content.setVisibility(View.GONE);button(c,parent,label,false,()->content.setVisibility(content.getVisibility()==View.VISIBLE?View.GONE:View.VISIBLE));parent.addView(content);return content;}
 static Button button(Context c,LinearLayout parent,String label,boolean primary,Runnable action){Button b=new Button(c);b.setText(label);b.setTypeface(CaptionVisual.font(c,"noto"));b.setTextSize(15);b.setAllCaps(false);b.setMinHeight(dp(c,48));b.setPadding(dp(c,12),dp(c,8),dp(c,12),dp(c,8));b.setTextColor(TEXT);if(primary){GradientDrawable gradient=new GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT,new int[]{0xff0fb9b1,0xff3978f6});gradient.setCornerRadius(dp(c,28));b.setBackground(gradient);}else b.setBackground(background(c,CARD));b.setOnClickListener(v->action.run());LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.topMargin=dp(c,8);parent.addView(b,p);return b;}
}
