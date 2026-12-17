// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.Context;import org.json.*;import java.util.*;
/** Imports the existing Windows ReadingLayout export; never reads keys or account data. */
final class WindowsLayout {
 private static Object value(JSONObject o,String name){Object v=o.opt(name);return v==null?o.opt(Character.toUpperCase(name.charAt(0))+name.substring(1)):v;}
 private static JSONObject object(JSONObject o,String key){Object v=value(o,key);return v instanceof JSONObject?(JSONObject)v:new JSONObject();}
 private static double number(JSONObject o,String key,double fallback){Object v=value(o,key);return v instanceof Number?((Number)v).doubleValue():fallback;}
 private static JSONObject bounds(JSONObject o)throws JSONException{double l=number(o,"left",0),t=number(o,"top",0),r=number(o,"right",1),b=number(o,"bottom",1);if(!Double.isFinite(l+t+r+b)||l<0||t<0||r>1||b>1||r-l<.03||b-t<.03)throw new JSONException("Invalid region");return ReadingCards.box(l,t,r,b);}
 static JSONArray parse(String json)throws JSONException{
  if(json.length()>64000)throw new JSONException("Layout too large");JSONObject doc=new JSONObject(json);if(number(doc,"schema",0)!=1)throw new JSONException("Unsupported layout");Object data=value(doc,"areas");if(!(data instanceof JSONArray))throw new JSONException("Areas missing");JSONArray input=(JSONArray)data;if(input.length()<1||input.length()>32)throw new JSONException("Invalid card count");JSONArray output=new JSONArray();Set<String> ids=new HashSet<>();int dialogues=0;
  String[] kinds={"dialogue","phone","menu","instructions","notification","map","text","controls","tip"};
  for(int i=0;i<input.length();i++){JSONObject source=input.getJSONObject(i);Object type=value(source,"kind");String kind=type instanceof Number?((Number)type).intValue()>=0&&((Number)type).intValue()<kinds.length?kinds[((Number)type).intValue()]:"":String.valueOf(type).toLowerCase(Locale.ROOT);if(kind.equals("mapcard"))kind="map";if(!Arrays.asList(kinds).contains(kind))throw new JSONException("Unknown card type");String id="dialogue".equals(kind)?"dialogue":String.valueOf(value(source,"id"));if(id.length()>80||id.isEmpty()||id.equals("null")||!ids.add(id))throw new JSONException("Duplicate card");if(kind.equals("dialogue"))dialogues++;
   String name=String.valueOf(value(source,"name"));if(name.length()>60)throw new JSONException("Invalid name");JSONObject card=ReadingCards.card(id,name,kind,bounds(object(source,"source")),bounds(object(source,"output")),!Boolean.FALSE.equals(value(source,"enabled")));
   for(String key:new String[]{"fontSize","background","durationMs","intervalMs"}){Object v=value(source,key);if(v instanceof Number)card.put(key,v);}
   if(card.optInt("fontSize")<4||card.optInt("fontSize")>144||card.optInt("background")<0||card.optInt("background")>100)throw new JSONException("Invalid appearance");
   JSONObject appearance=object(source,"appearance");for(String key:new String[]{"font","align","vertical","backdrop","accent","accentOpacity","accentStrength","fadeMs","matchSize","phoneStyle","position","speakerColors","speakerColor","outline","notificationHoldMs"}){Object v=value(appearance,key);if(v==null)v=value(source,key);if(v instanceof String||v instanceof Number||v instanceof Boolean)card.put(key,v);}
   for(String key:new String[]{"structured","autoDetect","independent","mapStyle","ocrReader","labelPlacement","labelSide","phoneGoneMs","tipPlacement"}){Object v=value(source,key);if(v!=null)card.put(key,v);}
   Object variant=value(source,"variant");if("car".equals(variant)||"bike".equals(variant))card.put("variant",variant);output.put(card);
  }
  if(dialogues!=1)throw new JSONException("One dialogue card required");return output;
 }
 static JSONArray approved(Context c)throws JSONException{return approved(c,"phone-reading-profile.json");}
 static JSONArray approved(Context c,String asset)throws JSONException{try(java.io.InputStream in=c.getAssets().open(asset)){java.io.ByteArrayOutputStream bytes=new java.io.ByteArrayOutputStream();byte[] buffer=new byte[4096];int count;while((count=in.read(buffer))!=-1){if(bytes.size()+count>64000)throw new java.io.IOException("Layout too large");bytes.write(buffer,0,count);}return parse(bytes.toString("UTF-8"));}catch(java.io.IOException e){throw new JSONException("Approved profile unavailable");}}
 static int apply(Context c,String json)throws JSONException{JSONArray cards=parse(json);android.content.SharedPreferences prefs=c.getSharedPreferences("reading",0);String previous=ReadingCards.load(c).toString();prefs.edit().putString("cards-before-windows-import-076",previous).putString("cards-baseline-before-windows-import-076",prefs.getString(ReadingCards.BASE,previous)).putString(ReadingCards.BASE,cards.toString()).apply();ReadingCards.save(c,cards);return cards.length();}
}
