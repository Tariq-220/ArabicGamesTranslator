// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import org.json.JSONObject;
import org.json.JSONException;

/** Opt-in TV legibility. The effective style is never stored over the authored card. */
final class ScreenCaptionStyle {
 static final String KEY="readableOnTv";
 private ScreenCaptionStyle(){}
 static boolean enabled(JSONObject card){return card.optBoolean(KEY,false);}
 static JSONObject dialogue(JSONObject authored){
  if(!enabled(authored))return authored;
  try{
   return new JSONObject(authored.toString()).put("fontSize",Math.max(40,authored.optInt("fontSize",28)))
       .put("font","noto").put("background",0).put("backdrop","none").put("outline",true)
       .put("boldLabels",true).put("accent",false).put("speakerColors",false);
  }catch(JSONException invalid){return authored;}
 }
 static boolean supportsTvWeight(JSONObject appearance){return appearance!=null&&appearance.optBoolean("boldLabels",false);}
}
