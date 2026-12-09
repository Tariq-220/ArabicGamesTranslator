// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;import android.os.Bundle;import android.graphics.Color;import android.graphics.drawable.GradientDrawable;import android.text.InputType;import android.view.*;import android.widget.*;import org.json.*;
/** Hosts the card editor for sources that do not already have a live activity. */
public final class ReadingCardsActivity extends Activity {
 static volatile boolean previewActive;
 private ReadingCardPanel panel;
 @Override public void onCreate(Bundle state){
  setTheme(R.style.LiveCardEditor);super.onCreate(state);
  panel=new ReadingCardPanel(this,this::finish);
  PhoneInsets.fit(panel);setContentView(panel);
 }
 @Override protected void onResume(){
  super.onResume();previewActive=true;
  getWindow().clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);getWindow().setLayout(-1,-1);
 }
 @Override protected void onPause(){previewActive=false;super.onPause();}
 @Override protected void onActivityResult(int request,int result,android.content.Intent data){
  super.onActivityResult(request,result,data);panel.onActivityResult(request,result,data);
 }
 interface Value{void apply(int value);}
 static EditText number(LinearLayout root,String title,int initial,int min,int max,int step,Value changed){return numeric(root,title,initial,min,max,step,false,v->changed.apply((int)Math.round(v)));}
 private static double parse(String text){StringBuilder value=new StringBuilder();for(char c:text.trim().toCharArray())value.append(Character.isDigit(c)?(char)('0'+Character.getNumericValue(c)):c=='٫'||c==','?'.':c);return Double.parseDouble(value.toString());}
 private static String format(double n,boolean decimal){return String.format(java.util.Locale.ROOT,decimal?"%.1f":"%.0f",n);}
 static EditText numeric(LinearLayout root,String title,double initial,double min,double max,double step,boolean decimal,java.util.function.DoubleConsumer changed){Activity a=(Activity)root.getContext();root.addView(Ui.text(a,title,14));LinearLayout row=new LinearLayout(a);row.setLayoutDirection(View.LAYOUT_DIRECTION_LTR);row.setGravity(Gravity.CENTER_VERTICAL);row.setPadding(0,Ui.dp(a,2),0,Ui.dp(a,10));EditText value=new EditText(a);value.setContentDescription(title);value.setTextColor(Ui.TEXT);value.setTextSize(16);value.setTypeface(CaptionVisual.font(a,"noto"));value.setTextDirection(View.TEXT_DIRECTION_LTR);value.setBackground(Ui.background(a,Ui.BG));value.setSelectAllOnFocus(true);value.setSingleLine();value.setGravity(Gravity.CENTER);value.setInputType(InputType.TYPE_CLASS_NUMBER|(decimal?InputType.TYPE_NUMBER_FLAG_DECIMAL:0));value.setText(format(initial,decimal));Runnable commit=()->{try{double n=Math.max(min,Math.min(max,parse(value.getText().toString())));if(!Double.isFinite(n))throw new NumberFormatException();value.setText(format(n,decimal));changed.accept(n);}catch(NumberFormatException e){value.setText(format(initial,decimal));}};
  Button minus=new Button(a),plus=new Button(a);minus.setText("−");plus.setText("+");for(Button stepper:new Button[]{minus,plus}){stepper.setTextColor(Ui.ACCENT);stepper.setTextSize(22);stepper.setPadding(0,0,0,0);stepper.setMinWidth(0);stepper.setMinimumWidth(0);stepper.setBackground(Ui.background(a,0xff254354));}minus.setContentDescription("تقليل "+title);plus.setContentDescription("زيادة "+title);minus.setOnClickListener(v->{try{value.setText(format(Math.max(min,parse(value.getText().toString())-step),decimal));commit.run();}catch(NumberFormatException e){commit.run();}});plus.setOnClickListener(v->{try{value.setText(format(Math.min(max,parse(value.getText().toString())+step),decimal));commit.run();}catch(NumberFormatException e){commit.run();}});
  value.addTextChangedListener(new android.text.TextWatcher(){public void beforeTextChanged(CharSequence s,int start,int count,int after){}public void onTextChanged(CharSequence text,int start,int before,int count){try{double n=parse(text.toString());if(Double.isFinite(n)&&n>=min&&n<=max)changed.accept(n);}catch(NumberFormatException ignored){}}public void afterTextChanged(android.text.Editable e){}});value.setOnFocusChangeListener((v,focus)->{if(!focus)commit.run();});row.addView(minus,new LinearLayout.LayoutParams(Ui.dp(a,52),Ui.dp(a,48)));LinearLayout.LayoutParams vp=new LinearLayout.LayoutParams(0,Ui.dp(a,48),1);vp.setMargins(Ui.dp(a,8),0,Ui.dp(a,8),0);row.addView(value,vp);row.addView(plus,new LinearLayout.LayoutParams(Ui.dp(a,52),Ui.dp(a,48)));root.addView(row);return value;
 }
}
