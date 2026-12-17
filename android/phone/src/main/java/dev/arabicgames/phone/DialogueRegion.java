// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.Rect;import android.graphics.RectF;import com.google.mlkit.vision.text.Text;import java.util.*;import java.util.function.BiPredicate;
/** Select subtitle lines in video coordinates, including split speaker/body OCR lines. */
final class DialogueRegion{
 static final float[] RECOVERY={.10f,.58f,.80f,.41f};
 static int settle(String text,int configured){
  boolean speaker=PhoneAreas.dialogue(text.split("\n")[0]);
  if(configured<=0||text.length()>220)return configured;
  if((speaker||!text.contains("\n")&&text.trim().split("\\s+").length>=2)&&text.matches("(?s).*[.!?…]$"))return 0;
  if(speaker&&!text.contains("\n")&&text.trim().split("\\s+").length>=6
      &&!text.matches("(?i).*(?:[,;:]|\\b(?:and|or|but|to|of|the|because|with|for|that|if))$"))
   return Math.min(55,configured);
  return configured;
 }
 static float[] paddedLiveBounds(float[] box){
  float bottom=box[1]+box[3], center=box[0]+box[2]/2;
  if(box[1]<.79f||bottom<.90f||box[2]<.66f||center<.43f||center>.57f||box[3]>.17f)return box;
  float left=Math.max(0,box[0]-.035f),top=box[1]-.05f;
  return new float[]{left,top,Math.min(1,box[0]+box[2]+.035f)-left,Math.min(.995f,bottom+.025f)-top};
 }
 static boolean knownRecoveryCandidate(Selection selection,int width,int height,float[] roi){
  if(selection.bounds==null||selection.text.trim().split("\\s+").length<5)return false;
  Rect bounds=selection.bounds;
  float center=roi[0]+roi[2]*bounds.exactCenterX()/Math.max(1,width);
  float top=roi[1]+roi[3]*bounds.top/Math.max(1,height);
  return center>=.36f&&center<=.64f&&top>=.79f&&top<=.95f;
 }
 static int liveSettle(Selection selection,String text,int configured,int width,int height,float[] roi){
  int settled=liveSettle(text,configured,selection.labelled);
  if(settled<=0||roi[1]<.73f||selection.bounds==null||text.lines().count()!=2||text.length()>220
      ||text.trim().split("\\s+").length<5||!text.matches("(?s).*[.!?…]$"))return settled;
  Rect bounds=selection.bounds;
  float center=roi[0]+roi[2]*bounds.exactCenterX()/Math.max(1,width);
  float bottom=roi[1]+roi[3]*bounds.bottom/Math.max(1,height);
  return center>=.36f&&center<=.64f&&bottom>=.84f&&bottom<=.985f?0:settled;
 }
 static int liveSettle(String text,int configured,boolean anchored){
  int settled=settle(text,configured);
  if(anchored&&settled>0&&text.length()<=220&&!text.contains("\n")
      &&text.trim().split("\\s+").length>=3
      &&!text.matches("(?i).*(?:[,;:]|\\b(?:and|or|but|to|of|the|because|with|for|that|if))$"))return 0;
  return settled;
 }
 static boolean central(Rect b,int width,int height,float[] roi){float x=roi[0]+roi[2]*b.exactCenterX()/Math.max(1,width),y=roi[1]+roi[3]*b.exactCenterY()/Math.max(1,height);return x>=.18f&&x<=.82f&&y>=.48f;}
 static final class Line{final String text;final Rect box;Line(String text,Rect box){this.text=text;this.box=box;}}
 static final class Selection{final String text,reason;final int rawLines,accepted;final Rect bounds;final boolean labelled;Selection(String text,String reason,int rawLines,int accepted,Rect bounds,boolean labelled){this.text=text;this.reason=reason;this.rawLines=rawLines;this.accepted=accepted;this.bounds=bounds;this.labelled=labelled;}}
 static List<Line> lines(Text result){List<Line> out=new ArrayList<>();for(Text.TextBlock block:result.getTextBlocks())for(Text.Line line:block.getLines())out.add(new Line(line.getText(),line.getBoundingBox()));return out;}
 static boolean recovery(float[] region){return Arrays.equals(region,RECOVERY);}
 private static boolean anchor(Line l,int w,int h,float[] roi){if(!PhoneAreas.dialogue(CaptionPolicy.canonical(l.text)))return false;return l.box==null||roi[1]+roi[3]*l.box.exactCenterY()/Math.max(1,h)>=.48f;}
 private static boolean follows(Rect a,Rect b){int height=Math.max(a.height(),b.height());int gap=Math.max(a.left,b.left)-Math.min(a.right,b.right);boolean sameRow=Math.abs(a.exactCenterY()-b.exactCenterY())<=height*.6f&&gap<=height*4;boolean nextRow=b.top>=a.top&&b.top-a.bottom<height*2&&gap<height;return sameRow||nextRow;}
 static Selection select(List<Line> input,int width,int height,float[] roi,boolean strict,BiPredicate<String,RectF> excluded){
  List<Line> anchors=new ArrayList<>();for(Line line:input)if(anchor(line,width,height,roi))anchors.add(line);
  if(strict&&anchors.isEmpty())return new Selection("",input.isEmpty()?"empty_ocr":"recovery_requires_speaker",input.size(),0,null,false);
  List<Line> kept=new ArrayList<>();int outside=0,owned=0,unrelated=0;
  for(Line line:input){Rect box=line.box;boolean speaker=anchors.contains(line);if(box!=null){if(!speaker&&!central(box,width,height,roi)){outside++;continue;}if(!speaker&&excluded.test(line.text,new RectF(box.left/(float)width,box.top/(float)height,box.right/(float)width,box.bottom/(float)height))){owned++;continue;}}
   if(!anchors.isEmpty()&&!speaker&&box!=null&&anchors.stream().noneMatch(a->a.box!=null&&follows(a.box,box))){unrelated++;continue;}kept.add(line);
  }
  kept.sort(Comparator.comparingInt(l->l.box==null?Integer.MAX_VALUE:l.box.top));List<Line> ordered=new ArrayList<>();for(int at=0;at<kept.size();){Line first=kept.get(at);List<Line> row=new ArrayList<>();row.add(first);int end=at+1;while(end<kept.size()&&first.box!=null&&kept.get(end).box!=null&&Math.abs(first.box.exactCenterY()-kept.get(end).box.exactCenterY())<=Math.max(first.box.height(),kept.get(end).box.height())*.6f)row.add(kept.get(end++));row.sort(Comparator.comparingInt(l->l.box==null?0:l.box.left));ordered.addAll(row);at=end;}
  StringBuilder text=new StringBuilder();Rect bounds=null;Line previous=null;
  for(Line line:ordered){if(text.length()>0){boolean same=previous.box!=null&&line.box!=null&&Math.abs(previous.box.exactCenterY()-line.box.exactCenterY())<=Math.max(previous.box.height(),line.box.height())*.6f;text.append(same?' ':'\n');}text.append(line.text);if(line.box!=null){if(bounds==null)bounds=new Rect(line.box);else bounds.union(line.box);}previous=line;}
  String selected=text.toString().trim();if(selected.matches("(?s)[^:]{1,45}:\\s*"))selected="";
  String reason=!selected.isEmpty()?"selected":input.isEmpty()?"empty_ocr":owned>0?"owned_geometry":outside>0?"outside_dialogue_region":unrelated>0?"outside_subtitle_cluster":"speaker_without_body";
  return new Selection(selected,reason,input.size(),kept.size(),bounds,!anchors.isEmpty());
 }
 static String reason(String code){switch(code){case "empty_ocr":return "لم يظهر نص داخل الصورة";case "recovery_requires_speaker":return "البحث الموسّع لم يجد حوارًا مؤكدًا";case "owned_geometry":return "النص داخل مربع بطاقة أخرى";case "outside_dialogue_region":return "النص خارج موضع الحوار";case "outside_subtitle_cluster":return "النص منفصل عن أسطر الحوار";case "speaker_without_body":return "قُرئ اسم المتحدث دون الجملة";default:return "قُبل نص الحوار";}}
 static float[] tracked(Selection selection,int w,int h,float[] roi){if(selection.bounds==null||!selection.labelled||selection.text.isEmpty())return null;float t=Math.max(.48f,roi[1]+roi[3]*selection.bounds.top/Math.max(1,h)-.04f),b=Math.min(.995f,roi[1]+roi[3]*selection.bounds.bottom/Math.max(1,h)+.055f);float size=Math.max(.14f,b-t);t=Math.min(t,.995f-size);return new float[]{.10f,t,.80f,size};}
 static Selection select(Text result,int width,int height,float[] roi,boolean strict,BiPredicate<String,RectF> excluded){return select(lines(result),width,height,roi,strict,excluded);}
 static String text(Text result,int width,int height,float[] roi){return text(result,width,height,roi,(text,box)->false);}
 static String text(Text result,int width,int height,float[] roi,BiPredicate<String,RectF> excluded){return select(result,width,height,roi,false,excluded).text;}
}
