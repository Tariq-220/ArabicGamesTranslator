// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.Color;
import org.json.*;
import java.util.*;
import java.util.regex.*;
/** Source-grounded shared rules for dialogue, phone cards and objectives. No provider calls. */
final class CaptionPolicy {
 static final Map<String,String> NAMES=new LinkedHashMap<>();static{
  String[] en={"Jason","Lucia","Mia","Terro","Noah","Local","Locals","Tourist","Tourists","Driver","Stranger","Karim","Raul","Wade","Kenton","Andy","Brian","Billy","Vicki","Kyle","Dook","Andrea","Sinfrontera","Dre'Quan","Dre'Quån","DWNPLY","San4San","Only Raw Records","WhatUp","Jack of Hearts","Bayside Apartments","Cellerica","Dodos Rising"};
  String[] ar={"جيسون","لوسيا","ميا","تيرو","نوح","أحد السكان","السكان","السائح","السياح","السائق","الغريب","كريم","راؤول","وايد","كينتون","آندي","براين","بيلي","فيكي","كايل","دوك","أندريا","سينفرونتيرا","دري كوان","دري كوان","داونبلاي","سان فور سان","أونلي راو ريكوردز","وات أب","جاك أوف هارتس","شقق بايسايد","سيليريكا","دودوز رايزينغ"};
  for(int i=0;i<en.length;i++)NAMES.put(en[i],ar[i]);
 }
 static String name(String value){for(String key:NAMES.keySet())if(key.equalsIgnoreCase(value.trim()))return NAMES.get(key);return null;}
 static String canonical(String source){StringBuilder out=new StringBuilder();for(String row:source.split("\\n")){
  int colon=row.indexOf(':');if(colon>0&&colon<45){String label=row.substring(0,colon).trim();for(String known:NAMES.keySet()){
   if(label.equalsIgnoreCase(known)||label.matches("(?i)^[•–—,._ -]*[psefvicglou]?[•–—,._ -]+"+Pattern.quote(known)+"$")){row=known+row.substring(colon);break;}
  }}if(out.length()>0)out.append('\n');out.append(row);
 }return out.toString();}
 static String localize(String source,String arabic){source=canonical(source);for(Map.Entry<String,String> term:NAMES.entrySet()){
  if(Arrays.asList("Local","Locals","Driver").contains(term.getKey())&&!Pattern.compile("(?im)^"+Pattern.quote(term.getKey())+":").matcher(source).find())continue;
  String pattern="(?i)(?<![A-Za-z])"+Pattern.quote(term.getKey())+"(?![A-Za-z])";
  if(Pattern.compile(pattern).matcher(source).find())arabic=arabic.replaceAll(pattern,Matcher.quoteReplacement(term.getValue()));
 }StringBuilder out=new StringBuilder();for(String row:arabic.split("\\n")){
  int colon=row.indexOf(':');if(colon>0&&colon<45){String label=row.substring(0,colon).trim(),rest=row.substring(colon+1).trim();if(NAMES.containsValue(label)&&rest.startsWith(label+":"))row=label+": "+rest.substring(label.length()+1).trim();}
  if(out.length()>0)out.append('\n');out.append(row);
 }return out.toString();}
 static String key(String text){return dev.arabicgames.SubtitleGate.fingerprint(canonical(text))+(text.contains("?")?"?":"");}
 static boolean sharesTurn(String a,String b){if(!a.contains("\n")&&!b.contains("\n"))return false;Set<String> old=new HashSet<>();for(String row:canonical(a).split("\n"))if(row.contains(":"))old.add(key(row)+(row.contains("?")?"?":""));for(String row:canonical(b).split("\n"))if(row.length()>=12&&row.contains(":")&&old.contains(key(row)+(row.contains("?")?"?":"")))return true;return false;}
 static String repetition(String source,String output){
  if(source.matches("(?s).*\\b(\\w+\\s+\\w+)\\s+.*\\b\\1\\b.*"))return output;
  int colon=output.indexOf(':');String label=colon>0&&colon<45?output.substring(0,colon+1)+" ":"",body=label.isEmpty()?output:output.substring(colon+1).trim();String[] words=body.split("\\s+");
  if(words.length<8||words.length>320||body.contains("\n"))return output;
  for(int copies=4;copies>=2;copies--){if(words.length%copies!=0||words.length/copies<4)continue;int n=words.length/copies;boolean same=true;for(int i=n;i<words.length;i++)if(!words[i].replaceAll("[^\\p{L}\\p{N}]","").equals(words[i%n].replaceAll("[^\\p{L}\\p{N}]",""))){same=false;break;}if(same)return label+String.join(" ",Arrays.copyOf(words,n));}
  return output;
 }
 static boolean partial(String next,String old){if(next.length()<old.length()*.55)return false;String[] newer=next.split(" "),older=old.split(" ");if(newer.length<5||newer.length>=older.length||!next.replaceAll("[^0-9]","").equals(old.replaceAll("[^0-9]",""))||negation(next)!=negation(old))return false;int cursor=0;for(String word:newer){while(cursor<older.length&&!word.equals(older[cursor])&&!(word.length()>=4&&older[cursor].length()>=6&&older[cursor].startsWith(word)))cursor++;if(cursor++>=older.length)return false;}return true;}
 static boolean negation(String text){return Pattern.compile("\\b(?:not|no|never|cannot|cant|dont|wont|isnt)\\b").matcher(text).find();}
 static boolean inventory(String text){Set<String> fields=new HashSet<>();for(String row:text.split("\\n"))if(row.trim().matches("(?i)(?:ITEMS|WEAPONS|UNARMED|IN HAND|DAMAGE|ACCUR[A-Z]*|ACCURI|HANDL[A-Z]*|RANGE|SPEED|ACCEL[A-Z]*|OFF-R[A-Z-]*|MODS|SELL VALUE|REGISTRATION FEE|PARKING SPOTS|TAKE VALUE|CASH DRAWER|VAULT|FEATURES|SECURITY|STYLE)"))fields.add(row.trim().toUpperCase(Locale.ROOT));return fields.size()>=2;}
 static boolean surface(String value){try{int c=Color.parseColor(value),r=Color.red(c),g=Color.green(c),b=Color.blue(c);return Math.min(r,Math.min(g,b))>125&&Math.max(r,Math.max(g,b))-Math.min(r,Math.min(g,b))<80||b>150&&g>75&&b-r>45;}catch(IllegalArgumentException e){return false;}}
 static boolean body(String text){return text.matches("(?s).*[!?…].*")||text.matches("(?s).*\\s+[a-z][A-Za-z'’]*.*")||text.matches("(?i)(?:Hey|Hi|Hello|Okay|OK|Thanks|Yes|No|Sure|Fine|Sorry|Agreed|Maybe|Wait|Done)")||text.matches("(?i)Map Pin (?:Unavailable|Expired)");}
 static boolean heading(String text){return name(text)!=null||!text.equals(text.toUpperCase(Locale.ROOT))&&text.matches("[A-Z][A-Za-z'’-]*(?:[, ]+[A-Z][A-Za-z'’-]*){0,3}");}
 static String cleanMap(String row){return row.replaceFirst("(?i)^[JL]\\s+(Jason|Lucia) only$","$1 only");}
 static JSONObject objective(JSONObject card,String source,String text)throws JSONException{
  text=text.replaceAll("\\s+"," ").trim();float[] old=ReadingCards.bounds(card,"output"),reading=ReadingCards.bounds(card,"source");int font=card.optInt("fontSize",28);
  double width=Math.min(.96,Math.max(old[2],(text.length()*font*.8+font*1.3)/1920)),height=font*1.85/1080,left=Math.max(0,Math.min(1-width,old[0]+old[2]/2-width/2)),top=Math.max(0,Math.min(1-height,old[1]));
  if(reading[1]>.3&&top+height>reading[1]-.006)top=Math.max(0,reading[1]-height-.006);
  JSONObject cell=new JSONObject().put("source",source).put("text",text).put("box",ReadingCards.box(0,0,1,1)).put("lineHeight",font/(height*1080)).put("background","#16243E").put("foreground","#FFFFFF");
  return new JSONObject().put("output",ReadingCards.box(left,top,left+width,top+height)).put("panel",new JSONObject().put("kind","objective").put("width",(int)Math.ceil(width*1920)).put("height",(int)Math.ceil(height*1080)).put("cells",new JSONArray().put(cell)));
 }
}
