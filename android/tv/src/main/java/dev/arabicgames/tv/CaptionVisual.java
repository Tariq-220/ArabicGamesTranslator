// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.tv;
import android.content.Context;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.text.SpannableString;
import android.text.Spanned;
import android.text.style.ForegroundColorSpan;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.widget.TextView;
import org.json.JSONObject;
import java.util.HashMap;
import java.util.Map;

/** Shared font/backdrop identifiers with Windows; no HTML, scripts or remote fonts. */
final class CaptionVisual {
 private static final Map<String,Typeface> fonts=new HashMap<>();
 static Typeface font(Context c,String id){
  String file;switch(id){case "tajawal":file="Tajawal-Regular.ttf";break;case "cairo":file="Cairo.ttf";break;case "changa":file="Changa.ttf";break;case "lalezar":file="Lalezar-Regular.ttf";break;default:file="NotoSansArabic.ttf";}
  Typeface f=fonts.get(file);if(f==null){f=Typeface.createFromAsset(c.getAssets(),"fonts/"+file);fonts.put(file,f);}return f;
 }
 static int color(String value,int fallback){return value!=null&&value.matches("#[0-9a-fA-F]{6}")?Color.parseColor(value):fallback;}
 static void apply(TextView view,JSONObject a,int opacity,float size){
  if(a==null)a=new JSONObject();Typeface base=font(view.getContext(),a.optString("font","noto"));boolean bold=a.optBoolean("boldLabels",false);view.setTypeface(android.os.Build.VERSION.SDK_INT>=28?Typeface.create(base,bold?700:500,false):Typeface.create(base,bold?Typeface.BOLD:Typeface.NORMAL));
  view.setTextSize(TypedValue.COMPLEX_UNIT_PX,size);view.setTextDirection(View.TEXT_DIRECTION_RTL);view.setTextColor(Color.WHITE);
  String align=a.optString("align","center");view.setGravity(("right".equals(align)?Gravity.RIGHT:"left".equals(align)?Gravity.LEFT:Gravity.CENTER_HORIZONTAL)|Gravity.CENTER_VERTICAL);
  String back=a.optString("backdrop","game");GradientDrawable bg=new GradientDrawable();bg.setColor("none".equals(back)?Color.TRANSPARENT:(Math.max(0,Math.min(100,opacity))*255/100<<24)|0x080a10);bg.setCornerRadius("rounded".equals(back)?size*.22f:0);view.setBackground(background(a,bg,opacity,size));
  view.setPadding((int)(size*.45),(int)(size*.12),(int)(size*.45),(int)(size*.18));
  float shadow=a.optBoolean("outline",true)?bold&&"none".equals(back)?Math.max(2.5f,size*.13f):2.5f:0;
  view.setShadowLayer(shadow,0,bold&&"none".equals(back)?0:1,Color.BLACK);
  view.setLineSpacing(0,1.12f);view.setIncludeFontPadding(false);
 }
 /** Same 1920-wide video units as Windows/TV; Android density must not enlarge captions. */
 static float previewSize(Context c,int pictureWidth,int fontSize){
  int bounded=Math.max(4,Math.min(144,fontSize));return Math.max(2,pictureWidth*bounded/1920f);
 }
 /** Output is an anchor and a maximum width, never the size of the painted backdrop. */
 static android.widget.FrameLayout.LayoutParams placeText(TextView label,JSONObject appearance,int opacity,int fontSize,int width,int height,double left,double top,double right,double bottom,boolean objective){
  float size=previewSize(label.getContext(),width,fontSize);apply(label,appearance,opacity,size);
  label.setMaxLines(objective?1:Integer.MAX_VALUE);if(objective)label.setEllipsize(android.text.TextUtils.TruncateAt.END);
  int maxWidth=Math.max(1,(int)((right-left)*width));
  label.setMaxWidth(maxWidth);label.setMaxHeight(Math.max(4,(int)((bottom-top)*height)));label.setAutoSizeTextTypeUniformWithConfiguration(1,Math.max(2,Math.round(size)),1,TypedValue.COMPLEX_UNIT_PX);if(objective)label.setMaxLines(1);label.measure(View.MeasureSpec.makeMeasureSpec(maxWidth,View.MeasureSpec.AT_MOST),View.MeasureSpec.makeMeasureSpec(height,View.MeasureSpec.AT_MOST));
  int w=Math.max(1,label.getMeasuredWidth()),h=Math.max(1,label.getMeasuredHeight());String align=appearance==null?"center":appearance.optString("align","center"),vertical=appearance==null?"top":appearance.optString("vertical","top");
  double x="left".equals(align)?left*width:"right".equals(align)?right*width-w:(left+right)*width/2-w/2d;
  double y="bottom".equals(vertical)?bottom*height-h:"center".equals(vertical)?(top+bottom)*height/2-h/2d:top*height;
  android.widget.FrameLayout.LayoutParams result=new android.widget.FrameLayout.LayoutParams(w,h,Gravity.TOP|Gravity.LEFT);result.leftMargin=(int)Math.max(0,Math.min(width-w,x));result.topMargin=(int)Math.max(0,Math.min(height-h,y));return result;
 }
 static android.graphics.drawable.Drawable background(JSONObject a,GradientDrawable inner,int opacity,float size){
  String back=a==null?"game":a.optString("backdrop","game");
  if("game".equals(back)){inner.setColor((Math.max(0,Math.min(100,opacity))*255/100<<24)|0x16243e);}
  if(a==null||!a.optBoolean("accent",false))return inner;
  if("none".equals(back))inner.setColor((Math.max(0,Math.min(100,opacity))*255/100<<24)|0x0a0614);
  GradientDrawable outer=new GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT,new int[]{0xffff2d95,0xffff7a45,0xffffc94a,0xffb45cff,0xff2fd6ff});
  int alpha=Math.max(0,Math.min(100,a.optInt("accentOpacity",100)))*255/100;float strength=Math.max(0,Math.min(100,a.optInt("accentStrength",100)))/100f;
  int[] colors={0xffff2d95,0xffff7a45,0xffffc94a,0xffb45cff,0xff2fd6ff};for(int i=0;i<colors.length;i++){int c=colors[i],g=(Color.red(c)+Color.green(c)+Color.blue(c))/3;colors[i]=Color.argb(alpha,(int)(g+(Color.red(c)-g)*strength),(int)(g+(Color.green(c)-g)*strength),(int)(g+(Color.blue(c)-g)*strength));}outer.setColors(colors);
  android.graphics.drawable.LayerDrawable result=new android.graphics.drawable.LayerDrawable(new android.graphics.drawable.Drawable[]{outer,inner});int inset=Math.max(2,Math.round(size/16));result.setLayerInset(1,inset,inset,inset,inset);return result;
 }
 static CharSequence speaker(String text,JSONObject a){
  SpannableString s=new SpannableString(text);int offset=0;for(String row:text.split("\n",-1)){
  int end=row.indexOf(':');if(end<1||end>45){offset+=row.length()+1;continue;}
  String value=a==null?"auto":a.optString("speakerColor","auto");int color=Color.WHITE;
  if(a==null||a.optBoolean("speakerColors",true)){
   if("auto".equals(value)){String name=row.substring(0,end).trim();color=name.equals("جيسون")||name.equals("جايسون")?0xfff2d87a:name.equals("لوسيا")?0xfff39aba:0xff70dde7;}else color=color(value,Color.WHITE);
  }
  s.setSpan(new ForegroundColorSpan(color),offset,offset+end+1,Spanned.SPAN_EXCLUSIVE_EXCLUSIVE);offset+=row.length()+1;}return s;
 }
}
