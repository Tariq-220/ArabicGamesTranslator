// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
/** An identical recent utterance can confirm a damaged label, never a different known speaker. */
final class DialogueContinuity {
 static String uniqueLines(String text){
  if(!text.contains("\n"))return text;
  java.util.Set<String> seen=new java.util.HashSet<>();
  java.util.List<String> lines=new java.util.ArrayList<>();
  for(String line:text.split("\n")){
   String key=line.toLowerCase(java.util.Locale.ROOT).replaceAll("[\\p{M}\\p{P}]","")
       .replaceAll("\\s+"," ").trim()+(line.matches(".*[؟?].*")?"?":"");
   if(!key.isEmpty()&&seen.add(key))lines.add(line);
  }
  return String.join("\n",lines);
 }
 private String previous="";private long seen,changedAt;private int epoch=-1;
 String filter(String text,long now,int generation){if(generation!=epoch){previous="";epoch=generation;}if(text.isEmpty()){if(now-seen>650)previous="";return text;}if(!previous.isEmpty()&&now-seen<=2000&&CaptionPolicy.key(previous).equals(CaptionPolicy.key(text))){
  text=previous;
 }else if(!previous.isEmpty()&&now-seen<=2000&&previous.indexOf(':')<0&&text.indexOf(':')<0
     &&previous.contains("?")==text.contains("?")
     &&(ocrVariant(previous,text)||now-changedAt<=480&&previous.matches("(?s).*[.!…]$")&&ocrFragment(previous,text))){
  text=previous;
 }else if(!previous.isEmpty()&&now-seen<=2000&&!text.contains("\n")&&!previous.contains("\n")){
  int a=previous.indexOf(':'),b=text.indexOf(':');
  String priorLabel=a>0&&a<45?previous.substring(0,a).trim():"",nextLabel=b>0&&b<45?text.substring(0,b).trim():"";
  String oldText=priorLabel.isEmpty()?previous:previous.substring(a+1).trim();
  String newText=nextLabel.isEmpty()?text:text.substring(b+1).trim();
  boolean knownChange=CaptionPolicy.name(priorLabel)!=null&&CaptionPolicy.name(nextLabel)!=null
      &&!CaptionPolicy.key(priorLabel).equals(CaptionPolicy.key(nextLabel));
  if(!knownChange&&(!priorLabel.isEmpty()||CaptionPolicy.name(nextLabel)!=null)
      &&(priorLabel.isEmpty()||nextLabel.isEmpty()||CaptionPolicy.key(priorLabel).equals(CaptionPolicy.key(nextLabel)))
      &&oldText.contains("?")==newText.contains("?")
      &&(CaptionPolicy.key(oldText).equals(CaptionPolicy.key(newText))||ocrVariant(oldText,newText)
         ||now-changedAt<=480&&ocrFragment(oldText,newText)))text=previous;
  else if(a>0&&a<45){String author=previous.substring(0,a),oldBody=previous.substring(a+1).trim(),label=b>0&&b<45?text.substring(0,b).trim():"",body=b>0&&b<45?text.substring(b+1).trim():text;
   boolean same=CaptionPolicy.key(oldBody).equals(CaptionPolicy.key(body));
   if(CaptionPolicy.name(author)!=null&&(label.isEmpty()&&same||CaptionPolicy.name(label)==null&&same&&near(label,author)))text=previous;
   else if(label.isEmpty()&&oldBody.split("\\s+").length>=5&&body.split("\\s+").length>=4&&body.length()>=oldBody.length()*.8&&CaptionPolicy.negation(body.toLowerCase())==CaptionPolicy.negation(oldBody.toLowerCase())&&digits(body).equals(digits(oldBody))&&body.contains("?")==oldBody.contains("?")&&oldBody.toLowerCase().startsWith("hey, ")&&CaptionPolicy.key(oldBody.substring(5)).equals(CaptionPolicy.key(body)))text=previous;
  }
 }if(!text.isEmpty()){if(!text.equals(previous))changedAt=now;previous=text;seen=now;}return text;}
 private static boolean ocrFragment(String previous,String fragment){
  String full=CaptionPolicy.key(previous),shortened=CaptionPolicy.key(fragment);
  if(fragment.matches("(?s).*[.!?…]$")||shortened.split("\\s+").length<4
      ||shortened.length()*4<full.length()*3||!digits(full).equals(digits(shortened))
      ||CaptionPolicy.negation(full)!=CaptionPolicy.negation(shortened))return false;
  return full.startsWith(shortened+" ")||full.endsWith(" "+shortened);
 }
 private static boolean ocrVariant(String previous,String text){
  String a=CaptionPolicy.key(previous),b=CaptionPolicy.key(text);
  if(a.length()!=b.length()||a.split("\\s+").length<5
      ||CaptionPolicy.negation(a)!=CaptionPolicy.negation(b)||!digits(a).equals(digits(b)))return false;
  int difference=-1;
  for(int i=0;i<a.length();i++)if(a.charAt(i)!=b.charAt(i)){
   if(difference!=-1)return false;
   difference=i;
  }
  if(difference<0)return false;
  String pair=""+a.charAt(difference)+b.charAt(difference);
  return java.util.Set.of("il","li","uv","vu").contains(pair);
 }
 private static String digits(String s){return s.replaceAll("[^0-9]","");}
 private static boolean near(String candidate,String confirmed){String a=java.text.Normalizer.normalize(candidate,java.text.Normalizer.Form.NFD).replaceAll("\\p{M}","").toLowerCase(java.util.Locale.ROOT),b=java.text.Normalizer.normalize(confirmed,java.text.Normalizer.Form.NFD).replaceAll("\\p{M}","").toLowerCase(java.util.Locale.ROOT);return edit(a,b)||a.length()==b.length()+1&&"itlo".contains(a.substring(0,1))&&edit(a.substring(1),b);}
 private static boolean edit(String a,String b){if(Math.abs(a.length()-b.length())>1)return false;int i=0,j=0,edits=0;while(i<a.length()&&j<b.length()){if(a.charAt(i)==b.charAt(j)){i++;j++;}else{if(++edits>1)return false;if(a.length()>=b.length())i++;if(b.length()>=a.length())j++;}}return edits+(a.length()-i)+(b.length()-j)<=1;}
}
