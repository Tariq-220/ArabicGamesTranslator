// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.Color;
import org.json.*;
import java.util.*;
import java.util.regex.*;
/** Source-grounded shared rules for dialogue, phone cards and objectives. No provider calls. */
final class CaptionPolicy {
 static final Map<String,String> NAMES=new LinkedHashMap<>();static{
  String[] en={"In Spanish","Staff Member","Cops","Pilot","Vagrants","Vagrant","Worker","Security Guard","Security Guards","Local","Locals","Driver","Stranger","Cop","Tourist","Tourists","Officer","Man","Woman","Passenger","Automated Voice","Flamingo Man","Eddie","Valentina","Santino","Tomas","Jason","Lucia","Mia","Yago","Marta","Marta \"Bebé\"","Tyrone","Dook","Rex Byers","Winners Do","Terro","Noah","Dodos Rising","Donnie","Leonida","Vicki","Kyle","Raul","Dre'Quan","Karim","Boobie","Wade","Billy","Kenton","Andy","Shirley","Brian","John","Arthur","Marston","Atreus","Kratos","Mimir","Andrea","Felipe","Nicole","Sinfrontera","DWNPLY","San4San","Only Raw Records","WhatUp","Dre'Quån","Jack of Hearts","Bayside Apartments","Cellerica"};
  String[] ar={"بالإسبانية","الموظف","رجال الشرطة","الطيار","المتشردون","المتشرد","العامل","حارس الأمن","حراس الأمن","أحد السكان","السكان","السائق","الغريب","الشرطي","السائح","السياح","الشرطي","الرجل","المرأة","الراكب","الصوت الآلي","رجل الفلامنغو","إدي","فالنتينا","سانتينو","توماس","جيسون","لوسيا","ميا","ياغو","مارتا","مارتا «بيبي»","تايرون","دوك","ريكس بايرز","وينرز دو","تيرو","نوح","دودوز رايزينغ","دوني","ليونيدا","فيكي","كايل","راؤول","دري كوان","كريم","بوبي","وايد","بيلي","كينتون","آندي","شيرلي","براين","جون","آرثر","مارستون","أتريوس","كريتوس","ميمير","أندريا","فيليبي","نيكول","سينفرونتيرا","داونبلاي","سان فور سان","أونلي راو ريكوردز","وات أب","دري كوان","جاك أوف هارتس","شقق بايسايد","سيليريكا"};
  for(int i=0;i<en.length;i++)NAMES.put(en[i],ar[i]);NAMES.put("Workers","العمال");NAMES.put("Randy","راندي");NAMES.put("Manuel","مانويل");NAMES.put("Nate","نيت");NAMES.put("Jeremy","جيريمي");NAMES.put("Tyler","تايلر");
 }
 private static final Map<String,String> ALIASES=new HashMap<>();
 private static final Map<String,Pattern> TERMS=new LinkedHashMap<>();
 static {String[] bad={"Liason","Oason","Nason","ason","•son","ucia","iucia","Aucia","OLucia","VI-ucia","-Lucia","ILocal","[Local","جايسون","Sintrontera","S intron tera"};String[] good={"Jason","Jason","Jason","Jason","Jason","Lucia","Lucia","Lucia","Lucia","Lucia","Lucia","Local","Local","Jason","Sinfrontera","Sinfrontera"};for(int i=0;i<bad.length;i++)ALIASES.put(bad[i].toLowerCase(Locale.ROOT),good[i]);for(String key:NAMES.keySet())TERMS.put(key,Pattern.compile("(?i)(?<![A-Za-z])"+Pattern.quote(key)+"(?![A-Za-z])"));}
 static String speaker(String label){String value=label.trim();for(Map.Entry<String,String> e:NAMES.entrySet())if(e.getKey().equalsIgnoreCase(value)||e.getValue().equals(value))return e.getKey();String alias=ALIASES.get(value.toLowerCase(Locale.ROOT));if(alias!=null)return alias;
  for(String known:NAMES.keySet())if(value.toLowerCase(Locale.ROOT).endsWith(" "+known.toLowerCase(Locale.ROOT))){String prefix=value.substring(0,value.length()-known.length()).trim();if(prefix.length()<=6&&prefix.matches("(?i)(?:[•–—,._ -]+|[•–—,._ -]*(?:[psefvicglou]|ji|jj|li|di|ea)[•–—,._ -]*)+"))return known;}return value;}
 static String name(String value){return NAMES.get(speaker(value));}
 static String canonical(String source){StringBuilder out=new StringBuilder();for(String row:source.split("\n")){int colon=row.indexOf(':');if(colon>0&&colon<45)row=speaker(row.substring(0,colon))+row.substring(colon);if(out.length()>0)out.append('\n');out.append(row);}return out.toString();}
 static String localize(String source,String arabic){source=canonical(source);for(Map.Entry<String,String> term:NAMES.entrySet()){
  if(Arrays.asList("Local","Locals","Driver").contains(term.getKey())&&!Pattern.compile("(?im)^"+Pattern.quote(term.getKey())+":").matcher(source).find())continue;
  String pattern="(?i)(?<![A-Za-z])"+Pattern.quote(term.getKey())+"(?![A-Za-z])";
  if(TERMS.get(term.getKey()).matcher(source).find())arabic=TERMS.get(term.getKey()).matcher(arabic).replaceAll(Matcher.quoteReplacement(term.getValue()));
 }List<String> authors=new ArrayList<>();for(String row:source.split("\\n")){int colon=row.indexOf(':');if(colon>0&&colon<45){String known=name(row.substring(0,colon));if(known!=null)authors.add(known);}}String[] translatedRows=arabic.split("\\n");List<Integer> labelled=new ArrayList<>();for(int i=0;i<translatedRows.length;i++){int colon=translatedRows[i].indexOf(':');if(colon>0&&colon<45)labelled.add(i);}if(!authors.isEmpty()&&authors.size()==labelled.size()&&arabic.matches("(?s).*[\u0600-\u06ff].*"))for(int i=0;i<authors.size();i++){int at=labelled.get(i);translatedRows[at]=authors.get(i)+": "+translatedRows[at].substring(translatedRows[at].indexOf(':')+1).trim();}arabic=String.join("\n",translatedRows);
 StringBuilder out=new StringBuilder();for(String row:arabic.split("\\n")){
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
  if(!"custom".equals(card.optString("position","custom"))&&reading[1]>.3&&top+height>reading[1]-.006)top=Math.max(0,reading[1]-height-.006);
  JSONObject cell=new JSONObject().put("source",source).put("text",text).put("box",ReadingCards.box(0,0,1,1)).put("lineHeight",font/(height*1080)).put("background","#16243E").put("foreground","#FFFFFF");
  return new JSONObject().put("output",ReadingCards.box(left,top,left+width,top+height)).put("panel",new JSONObject().put("kind","objective").put("width",(int)Math.ceil(width*1920)).put("height",(int)Math.ceil(height*1080)).put("cells",new JSONArray().put(cell)));
 }
}
