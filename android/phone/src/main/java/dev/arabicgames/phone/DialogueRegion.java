// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.Rect;import com.google.mlkit.vision.text.Text;import java.util.*;
/** Dialogue uses the central subtitle cluster, while authored crop coordinates remain unchanged. */
final class DialogueRegion{
 static int settle(String text,int configured){return configured>0&&text.length()<=220&&PhoneAreas.dialogue(text)&&text.matches("(?s).*[.!?…]$")?0:configured;}
 static boolean central(Rect b,int width,int height,float[] roi){float x=roi[0]+roi[2]*b.exactCenterX()/Math.max(1,width),y=roi[1]+roi[3]*b.exactCenterY()/Math.max(1,height);return x>=.18f&&x<=.82f&&y>=.48f;}
 static String text(Text result,int width,int height,float[] roi){return text(result,width,height,roi,(text,box)->false);}
 static String text(Text result,int width,int height,float[] roi,java.util.function.BiPredicate<String,android.graphics.RectF> excluded){List<Text.Line> lines=new ArrayList<>();for(Text.TextBlock b:result.getTextBlocks())lines.addAll(b.getLines());boolean labelled=lines.stream().anyMatch(l->PhoneAreas.dialogue(CaptionPolicy.canonical(l.getText()))&&(l.getBoundingBox()==null||central(l.getBoundingBox(),width,height,roi)));StringBuilder out=new StringBuilder();for(Text.Line line:lines){Rect b=line.getBoundingBox();if(b!=null){if(!central(b,width,height,roi)||excluded.test(line.getText(),new android.graphics.RectF(b.left/(float)width,b.top/(float)height,b.right/(float)width,b.bottom/(float)height)))continue;}String text=line.getText();if(labelled&&!PhoneAreas.dialogue(CaptionPolicy.canonical(text))&&b!=null){boolean continuation=lines.stream().filter(l->PhoneAreas.dialogue(CaptionPolicy.canonical(l.getText()))).anyMatch(l->{Rect a=l.getBoundingBox();return a!=null&&b.top>=a.top&&b.top-a.bottom<Math.max(a.height(),b.height())*2&&Math.min(a.right,b.right)>Math.max(a.left,b.left);});if(!continuation)continue;}if(out.length()>0)out.append('\n');out.append(text);}return out.toString();}
}
