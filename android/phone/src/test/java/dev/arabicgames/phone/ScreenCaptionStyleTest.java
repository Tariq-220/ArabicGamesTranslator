// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import org.json.JSONObject;
import org.junit.Test;
import static org.junit.Assert.*;

public class ScreenCaptionStyleTest {
 @Test public void togglingTheTvPresetDoesNotOverwriteAuthoredValuesOrCoordinates()throws Exception{
  JSONObject box=new JSONObject().put("left",.21).put("bottom",.845);
  JSONObject card=new JSONObject().put("fontSize",31).put("font","cairo").put("background",78)
      .put("outline",false).put("speakerColors",true).put("accent",true).put("output",box);
  assertSame(card,ScreenCaptionStyle.dialogue(card));
  card.put(ScreenCaptionStyle.KEY,true);
  JSONObject effective=ScreenCaptionStyle.dialogue(card);
  assertEquals(40,effective.getInt("fontSize"));
  assertEquals(0,effective.getInt("background"));
  assertEquals("none",effective.getString("backdrop"));
  assertTrue(effective.getBoolean("outline"));
  assertFalse(effective.getBoolean("speakerColors"));
  assertTrue(ScreenCaptionStyle.supportsTvWeight(effective));
  assertEquals(box.toString(),effective.getJSONObject("output").toString());
  assertEquals(31,card.getInt("fontSize"));
  assertEquals(78,card.getInt("background"));
  assertEquals("cairo",card.getString("font"));
  assertTrue(card.getBoolean("accent"));
  card.put(ScreenCaptionStyle.KEY,false);
  assertSame(card,ScreenCaptionStyle.dialogue(card));
 }
 @Test public void presetDoesNotShrinkLargerAuthoredFonts()throws Exception{
  JSONObject card=new JSONObject().put("fontSize",54).put(ScreenCaptionStyle.KEY,true);
  assertEquals(54,ScreenCaptionStyle.dialogue(card).getInt("fontSize"));
 }
}
