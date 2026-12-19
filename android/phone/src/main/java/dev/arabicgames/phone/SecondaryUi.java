// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.LayerDrawable;
import android.graphics.drawable.RippleDrawable;
import android.graphics.drawable.StateListDrawable;
import android.text.TextUtils;
import android.view.ViewGroup;
import android.widget.ArrayAdapter;
import android.widget.CompoundButton;
import android.widget.EditText;
import android.widget.Spinner;
import java.util.function.IntUnaryOperator;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Settings surfaces use the home palette without touching the player or captions. */
final class SecondaryUi {
 private SecondaryUi(){}
 static void heading(Activity a,LinearLayout root,String section,String title){
  if(!section.isEmpty())root.addView(HomeDashboard.label(a,section,12,HomeDashboard.SECONDARY,true));
  TextView name=HomeDashboard.label(a,title,24,Ui.TEXT,true);
  LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);
  p.bottomMargin=Ui.dp(a,14);root.addView(name,p);
 }
 static LinearLayout card(Activity a,LinearLayout parent,String title){
  LinearLayout surface=Ui.column(a);styleCard(a,surface);
  LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);p.bottomMargin=Ui.dp(a,10);
  parent.addView(surface,p);
  if(title!=null)surface.addView(HomeDashboard.label(a,title,15,Ui.TEXT,true));
  return surface;
 }
 static void styleCard(Activity a,LinearLayout surface){
  surface.setBackground(HomeDashboard.shape(a,HomeDashboard.SURFACE,HomeDashboard.EDGE,16));
  surface.setPadding(Ui.dp(a,12),Ui.dp(a,10),Ui.dp(a,12),Ui.dp(a,11));
 }
 static Button button(Activity a,LinearLayout parent,String label,boolean primary,Runnable action){
  Button b=Ui.button(a,parent,label,primary,action);
  b.setBackground(HomeDashboard.tap(a,primary?0xff1b3e43:0xff172b3b,primary?0xff417569:HomeDashboard.EDGE,12));
  b.setTextColor(primary?0xffcef5e8:Ui.TEXT);
  b.setTextSize(14);b.setGravity(Gravity.CENTER);
  return b;
 }
 private static final int FIELD=0xff172b3b, BORDER=0xff355366, FOCUS=0xff69baa9;
 static Spinner selector(Context c){
  Spinner selector=new Spinner(c,Spinner.MODE_DROPDOWN);
  selector.setLayoutDirection(View.LAYOUT_DIRECTION_RTL);
  selector.setMinimumHeight(Ui.dp(c,50));
  StateListDrawable states=new StateListDrawable();
  states.addState(new int[]{android.R.attr.state_focused},HomeDashboard.shape(c,FIELD,FOCUS,12));
  states.addState(new int[]{},HomeDashboard.shape(c,FIELD,BORDER,12));
  Drawable surface=new RippleDrawable(ColorStateList.valueOf(0x3178cebb),states,HomeDashboard.shape(c,0xffffffff,0,12));
  Drawable arrow=c.getDrawable(R.drawable.settings_chevron_down);
  if(arrow!=null){
   LayerDrawable control=new LayerDrawable(new Drawable[]{surface,arrow.mutate()});
   control.setLayerSize(1,Ui.dp(c,18),Ui.dp(c,18));
   control.setLayerGravity(1,Gravity.LEFT|Gravity.CENTER_VERTICAL);
   control.setLayerInset(1,Ui.dp(c,10),0,0,0);
   selector.setBackground(control);
  }else selector.setBackground(surface);
  selector.setPaddingRelative(Ui.dp(c,12),Ui.dp(c,4),Ui.dp(c,32),Ui.dp(c,4));
  selector.setPopupBackgroundDrawable(HomeDashboard.shape(c,HomeDashboard.SURFACE,BORDER,12));
  selector.setDropDownWidth(ViewGroup.LayoutParams.MATCH_PARENT);
  selector.setLayoutParams(new LinearLayout.LayoutParams(-1,-2));
  return selector;
 }
 static ArrayAdapter<String> choices(Context c,String[] values){
  return choices(c,values,position->Ui.TEXT);
 }
 static ArrayAdapter<String> choices(Context c,String[] values,IntUnaryOperator colors){
  return new ArrayAdapter<String>(c,android.R.layout.simple_spinner_item,values){
   private TextView row(int index,View reusable,boolean popup){
    TextView row=reusable instanceof TextView t?t:new TextView(c);
    row.setText(getItem(index));
    row.setTextColor(colors.applyAsInt(index));row.setTextSize(14);
    row.setTypeface(CaptionVisual.font(c,"noto"));
    row.setGravity(Gravity.RIGHT|Gravity.CENTER_VERTICAL);
    row.setTextAlignment(View.TEXT_ALIGNMENT_GRAVITY);
    row.setTextDirection(View.TEXT_DIRECTION_FIRST_STRONG);
    row.setMaxLines(popup?3:2);row.setEllipsize(TextUtils.TruncateAt.END);
    row.setMinHeight(Ui.dp(c,popup?48:42));
    row.setPadding(Ui.dp(c,popup?12:0),Ui.dp(c,4),Ui.dp(c,popup?12:0),Ui.dp(c,4));
    row.setBackground(popup?new RippleDrawable(ColorStateList.valueOf(0x2878cebb),null,
       HomeDashboard.shape(c,0xffffffff,0,9)):null);
    return row;
   }
   @Override public View getView(int i,View v,ViewGroup p){return row(i,v,false);}
   @Override public View getDropDownView(int i,View v,ViewGroup p){return row(i,v,true);}
  };
 }
 static void field(EditText text){
  Context c=text.getContext();
  StateListDrawable states=new StateListDrawable();
  states.addState(new int[]{android.R.attr.state_focused},HomeDashboard.shape(c,FIELD,FOCUS,12));
  states.addState(new int[]{},HomeDashboard.shape(c,FIELD,BORDER,12));
  text.setBackground(states);
  text.setTypeface(CaptionVisual.font(c,"noto"));
  text.setTextSize(14);
  text.setMinHeight(Ui.dp(c,50));
  text.setPaddingRelative(Ui.dp(c,12),Ui.dp(c,6),Ui.dp(c,12),Ui.dp(c,6));
 }
 static void choiceTint(CompoundButton button){
  int[][] state={new int[]{-android.R.attr.state_enabled},new int[]{android.R.attr.state_checked},new int[]{}};
  ColorStateList marker=new ColorStateList(state,new int[]{0xff657d90,HomeDashboard.MINT,HomeDashboard.SECONDARY});
  if(button instanceof android.widget.Switch toggle){
   toggle.setThumbTintList(marker);
   toggle.setTrackTintList(new ColorStateList(state,new int[]{0xff283b4b,0xff347768,0xff304656}));
  }else button.setButtonTintList(marker);
 }
 static LinearLayout fold(Activity a,LinearLayout parent,String label){
  LinearLayout body=Ui.column(a);styleCard(a,body);body.setVisibility(View.GONE);
  Button toggle=button(a,parent,label,false,()->{});
  toggle.setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
  toggle.setContentDescription(label+"، مطوي");
  Drawable arrow=a.getDrawable(R.drawable.settings_chevron_down);
  if(arrow!=null){
   arrow.setBounds(0,0,Ui.dp(a,18),Ui.dp(a,18));
   toggle.setCompoundDrawablesRelative(null,null,arrow,null);
   toggle.setCompoundDrawablePadding(Ui.dp(a,8));
  }
  toggle.setOnClickListener(v->{
   boolean open=body.getVisibility()!=View.VISIBLE;
   body.setVisibility(open?View.VISIBLE:View.GONE);
   toggle.setContentDescription(label+(open?"، مفتوح":"، مطوي"));
  });
  parent.addView(body);return body;
 }
}
