package dev.arabicgames.phone;

import android.content.Context;
import android.graphics.RectF;
import android.os.Looper;
import java.time.Duration;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CompletableFuture;
import org.json.JSONArray;
import org.json.JSONObject;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.Shadows;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class MapIsolation0522Test {
    private Context context;

    @Before public void reset(){
        context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
    }

    @Test public void mapClearsPreviousChatAndRejectsAuxiliaryReadsWhileKeepingControls()throws Exception{
        ReadingCards.save(context,new JSONArray().put(card("phone","phone")).put(card("map","map"))
                .put(card("notice","notification")).put(card("game-tip","tip")).put(card("controls","controls")));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->CompletableFuture.completedFuture("نص مترجم"),events::add,null)){
            PhoneStability089Test.accept(areas,0,DetectionParity070Test.chat(.1f));
            tick(140);
            assertTrue(PhoneStability089Test.visible(events).contains("phone"));
            PhoneStability089Test.accept(areas,1,mission());
            tick(140);
            assertTrue(areas.blocksDialogue());
            assertTrue(PhoneStability089Test.visible(events).contains("map"));
            assertFalse(PhoneStability089Test.visible(events).contains("phone"));
            PhoneStability089Test.accept(areas,0,mission());
            PhoneStability089Test.accept(areas,2,mission());
            PhoneStability089Test.accept(areas,3,mission());
            PhoneStability089Test.accept(areas,4,List.of(row("Recenter",.82f,.72f,.92f,.02f,"#222222"),
                    row("Add Marker",.82f,.80f,.92f,.02f,"#222222")));
            tick(140);
            assertEquals(java.util.Set.of("map","controls"),PhoneStability089Test.visible(events));
            tick(400);
            PhoneStability089Test.accept(areas,0,DetectionParity070Test.chat(.1f));
            tick(140);
            assertFalse(areas.blocksDialogue());
            assertTrue(PhoneStability089Test.visible(events).contains("phone"));
            assertFalse(PhoneStability089Test.visible(events).contains("map"));
        }
    }

    @Test public void buttonsOrMissionTextDetectMapEvenWithMapCardDisabled()throws Exception{
        ReadingCards.save(context,new JSONArray().put(card("notice","notification")));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->{fail("Map text reached the translation provider");return null;},events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(row("Meet with Abe",.5f,.46f,.65f,.024f,"#DADADA"),
                    row("Head to Abe's office to finalize the deal.",.5f,.50f,.74f,.020f,"#E0E0E0"),
                    row("Recenter",.81f,.73f,.90f,.018f,"#212121"),row("Add Marker",.81f,.79f,.91f,.018f,"#212121")));
            assertTrue(areas.blocksDialogue());
            tick(150);
            assertTrue(events.isEmpty());
        }
    }

    @Test public void missionPanelLeavesMapPlaceNamesAndSidebarOutsideItsRows(){
        List<PhoneAreas.Row> rows=new ArrayList<>(mission());
        rows.add(row("Meet with Abe",.08f,.24f,.23f,.024f,"#202020"));
        rows.add(row("Catalan Bay",.37f,.51f,.50f,.024f,"#192536"));
        assertEquals(3,MapCardPolicy.missionPanel(rows).size());
    }

    @Test public void repeatedMissingMapAnchorsReleaseDialogue()throws Exception{
        ReadingCards.save(context,new JSONArray().put(card("controls","controls")));
        try(PhoneAreas areas=new PhoneAreas(context,text->CompletableFuture.completedFuture("نص"),event->{},null)){
            PhoneStability089Test.accept(areas,0,List.of(row("Recenter",.82f,.72f,.92f,.02f,"#222222"),
                    row("Add Marker",.82f,.80f,.92f,.02f,"#222222")));
            assertTrue(areas.blocksDialogue());
            PhoneStability089Test.accept(areas,0,List.of());
            assertTrue(areas.blocksDialogue());
            PhoneStability089Test.accept(areas,0,List.of());
            assertFalse(areas.blocksDialogue());
        }
    }

    @Test public void pendingNoticeKeepsItsFullDisplayTimeAfterSourceCloses()throws Exception{
        ReadingCards.save(context,new JSONArray().put(card("notice","notification")));
        CompletableFuture<String> translation=new CompletableFuture<>();
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->translation,events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(row("Lucia",.82f,.70f,.86f,.020f,"#CCCCCC"),
                    row("Can you meet me later?",.81f,.730f,.93f,.019f,"#CCCCCC")));
            tick(600);
            PhoneStability089Test.accept(areas,0,List.of());
            tick(850);
            translation.complete("هل يمكنك مقابلتي لاحقًا؟");
            assertTrue(PhoneStability089Test.visible(events).contains("notice"));
            tick(1600);
            assertTrue(PhoneStability089Test.visible(events).contains("notice"));
            tick(700);
            assertFalse(PhoneStability089Test.visible(events).contains("notice"));
        }
    }

    @Test public void realPhoneNoticeStaysCompactAndExpiresPromptly()throws Exception{
        ReadingCards.save(context,new JSONArray().put(card("notice","notification").put("notificationHoldMs",1200)));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->CompletableFuture.completedFuture("هذا نص عربي طويل لاختبار حدود صندوق تنبيه الهاتف."),events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(row("Lucia",.82f,.70f,.86f,.020f,"#CCCCCC"),
                    row("Can you meet me later?",.81f,.730f,.93f,.019f,"#CCCCCC")));
            tick(140);
            JSONObject notice=events.get(events.size()-1),box=notice.getJSONObject("output");
            assertEquals(1800,notice.getInt("duration"));
            assertTrue(box.getDouble("right")-box.getDouble("left")<=.137);
            assertTrue(box.getDouble("bottom")<.70);
            PhoneStability089Test.accept(areas,0,List.of());
            tick(1830);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
        }
    }

    @Test public void readableNoticeUsesOriginalColorAndKeepsItsLeaseWithoutBlinking()throws Exception{
        ReadingCards.save(context,new JSONArray().put(card("notice","notification").put(ScreenCaptionStyle.KEY,true)));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->CompletableFuture.completedFuture("تم تحديث الخريطة"),events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(row("MAP UPDATED",.79f,.70f,.91f,.019f,"#CCCCCC")));
            JSONObject notice=events.get(events.size()-1);
            JSONObject position=notice.getJSONObject("output");
            JSONObject cell=notice.getJSONObject("panel").getJSONArray("cells").getJSONObject(0);
            assertTrue(position.getDouble("right")-position.getDouble("left")>=.249);
            assertTrue(position.getDouble("bottom")<.70);
            assertEquals("#CCCCCC",cell.getString("background"));
            assertTrue(cell.getBoolean("bubble"));
            tick(300);
            PhoneStability089Test.accept(areas,0,List.of(row("MAP UPDATED",.79f,.70f,.91f,.019f,"#CCCCCC")));
            assertTrue(events.stream().noneMatch(e->e.optBoolean("clear")));
            PhoneStability089Test.accept(areas,0,List.of());
            tick(2300);
            assertFalse(PhoneStability089Test.visible(events).contains("notice"));
        }
    }

    @Test public void dialogueDeduplicatesOcrLinesAndKeepsDifferentSpeakers(){
        assertEquals("Jason: Hold on!\nLucia: Hold on.",DialogueContinuity.uniqueLines("Jason: Hold on!\nJason: hold on.\nLucia: Hold on."));
        assertEquals("جيسون: انتظر!\nلوسيا: انتظر.",DialogueContinuity.uniqueLines("جيسون: انتظر!\nجيسون: انتظر.\nلوسيا: انتظر."));
    }

    private static List<PhoneAreas.Row> mission(){
        return List.of(row("MEET WITH ABE",.53f,.43f,.64f,.022f,"#242434"),
                row("Head to Abe's office to finalize the",.53f,.47f,.75f,.021f,"#242434"),
                row("details of your legal deal.",.53f,.505f,.71f,.021f,"#242434"));
    }

    private static JSONObject card(String id,String kind)throws Exception{
        JSONObject screen=ReadingCards.box(0,0,1,1);
        return ReadingCards.card(id,id,kind,screen,screen,true);
    }
    private static PhoneAreas.Row row(String source,float left,float top,float right,float height,String color){
        return new PhoneAreas.Row(source,new RectF(left,top,right,top+height),color,"#FFFFFF",false);
    }
    private static void tick(int millis){Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(millis));}
}
