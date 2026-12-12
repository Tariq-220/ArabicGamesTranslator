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
 private String previous="";private long seen;private int epoch=-1;
 String filter(String text,long now,int generation){if(generation!=epoch||text.isEmpty()){previous="";epoch=generation;}if(!previous.isEmpty()&&now-seen<=2000&&!text.contains("\n")&&!previous.contains("\n")){
  int a=previous.indexOf(':'),b=text.indexOf(':');if(a>0&&a<45){String author=previous.substring(0,a),oldBody=previous.substring(a+1).trim(),label=b>0&&b<45?text.substring(0,b).trim():"",body=b>0&&b<45?text.substring(b+1).trim():text;
   boolean same=CaptionPolicy.key(oldBody).equals(CaptionPolicy.key(body));
   if(CaptionPolicy.name(author)!=null&&(label.isEmpty()&&same||CaptionPolicy.name(label)==null&&same&&near(label,author)))text=previous;
   else if(label.isEmpty()&&oldBody.split("\\s+").length>=5&&body.split("\\s+").length>=4&&body.length()>=oldBody.length()*.8&&CaptionPolicy.negation(body.toLowerCase())==CaptionPolicy.negation(oldBody.toLowerCase())&&digits(body).equals(digits(oldBody))&&body.contains("?")==oldBody.contains("?")&&oldBody.toLowerCase().startsWith("hey, ")&&CaptionPolicy.key(oldBody.substring(5)).equals(CaptionPolicy.key(body)))text=previous;
  }
 }if(!text.isEmpty()){previous=text;seen=now;}return text;}
 private static String digits(String s){return s.replaceAll("[^0-9]","");}
 private static boolean near(String candidate,String confirmed){String a=java.text.Normalizer.normalize(candidate,java.text.Normalizer.Form.NFD).replaceAll("\\p{M}","").toLowerCase(java.util.Locale.ROOT),b=java.text.Normalizer.normalize(confirmed,java.text.Normalizer.Form.NFD).replaceAll("\\p{M}","").toLowerCase(java.util.Locale.ROOT);return edit(a,b)||a.length()==b.length()+1&&"itlo".contains(a.substring(0,1))&&edit(a.substring(1),b);}
 private static boolean edit(String a,String b){if(Math.abs(a.length()-b.length())>1)return false;int i=0,j=0,edits=0;while(i<a.length()&&j<b.length()){if(a.charAt(i)==b.charAt(j)){i++;j++;}else{if(++edits>1)return false;if(a.length()>=b.length())i++;if(b.length()>=a.length())j++;}}return edits+(a.length()-i)+(b.length()-j)<=1;}
}
