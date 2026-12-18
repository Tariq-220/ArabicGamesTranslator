package dev.arabicgames.phone;

import android.graphics.RectF;
import android.os.Looper;
import java.time.Duration;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CompletableFuture;
import org.json.JSONArray;
import org.json.JSONObject;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.Shadows;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class MapParagraph0523Test {
    private static final String GAME="Grand Theft Auto VI";

    @Test public void kittyLitterWrapKeepsParagraphsTitleAndProgressSeparate(){
        List<PhoneAreas.Row> raw=List.of(row("TAKE OUT KITTY LITTER",.10f),
                row("Look for drug containers, smoke,",.155f),row("and cooking equipment.",.19f),
                row("Kitty Litter is taking out Tyrone's",.245f),row("customers, and he wants all the",.28f),
                row("synthetics labs producing it",.315f),row("destroyed.",.35f),row("3 LABS DESTROYED",.405f));
        List<PhoneAreas.Row> blocks=MapCardPolicy.paragraphs(MapCardPolicy.missionPanel(raw));
        assertEquals(4,blocks.size());
        assertEquals("Look for drug containers, smoke, and cooking equipment.",blocks.get(1).source);
        assertTrue(blocks.get(2).source.endsWith("producing it destroyed."));
        assertEquals("3 LABS DESTROYED",blocks.get(3).source);
        assertTrue(blocks.get(1).sourceGlyphHeight<blocks.get(1).box.height());
        for(var block:blocks)
            assertNotNull(block.source,MapCardPolicy.ready(block.source)!=null?MapCardPolicy.ready(block.source):
                    CommunityCorrections.find(RuntimeEnvironment.getApplication(),GAME,block.source));
    }

    @Test public void upperTabRendersBelowAndKeepsTheOriginalUntouched(){
        RectF source=new RectF(420,25,470,43);
        RectF placed=LabelPlacement.fit(source,75,23,1000,600,false,"below",List.of(source));
        assertNotNull(placed);
        assertTrue(placed.top>source.bottom);
        assertEquals(source.centerX(),placed.centerX(),.01);
        assertEquals("Photo Studio",MenuEvidence.canonical("PHOTO STUDIC"));
        assertEquals("2D View",MenuEvidence.canonical("20 VIEW"));
    }

    @Test public void dialogueIgnoresTheCarPanelAndUsesOneCanonicalRepeatedLine(){
        String ui="JASON'S '68 STALLION\nACCESS\nSEL VALIE";
        assertEquals("",CaptionNoise.clean(RuntimeEnvironment.getApplication(),ui,GAME));
        String clean="Jason: We're gonna get to Cal, jump on that boat and disappear.";
        String damaged="Jason: VWe're gonna get to Cal, jump on that boat and disappear.";
        assertEquals(clean,DialogueProfile.english(damaged,GAME));
        assertEquals("جيسون: سنلحق بكال، ونركب القارب ونختفي.",
                CommunityCorrections.find(RuntimeEnvironment.getApplication(),GAME,clean));
    }

    @Test public void newlySelectedMapTitleClearsThePreviousCaptionBeforeTranslation()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
        AiPreferences.clearSession();
        JSONObject screen=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("map","Map","map",screen,screen,true)));
        List<JSONObject> events=new ArrayList<>();
        var pending=new CompletableFuture<String>();
        try(PhoneAreas areas=new PhoneAreas(context,text->text.contains("unfinished tests")?pending:
                CompletableFuture.completedFuture("نص مترجم"),events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(row("MEET WITH ABE",.10f),
                    row("Meet him at his office today.",.146f)));
            Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            PhoneStability089Test.accept(areas,0,List.of(row("UNFINISHED BUSINESS",.10f),
                    row("The unfinished tests need more work.",.146f)));
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
            Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));
            pending.complete("تحتاج الاختبارات إلى مزيد من العمل.");
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            assertTrue(events.get(events.size()-1).optString("text").contains("أعمال غير منتهية"));
        }
    }

    @Test public void menuClearsAfterConfirmedAbsenceWithoutWaitingForLongLease()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        JSONObject screen=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("menu","Menu","menu",screen,screen,true)));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->CompletableFuture.completedFuture("نص"),events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(menuRow("Map",.25f),menuRow("Game",.32f),
                    menuRow("Store",.39f),menuRow("Help",.46f)));
            assertEquals(3100,events.get(events.size()-1).optInt("duration"));
            PhoneStability089Test.accept(areas,0,List.of());
            assertEquals(java.util.Set.of("menu"),PhoneStability089Test.visible(events));
            PhoneStability089Test.accept(areas,0,List.of());
            Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(280));
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
        }
    }

    @Test public void menuClearsOnScheduleEvenWhenConfirmationDoesNotReturn()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        JSONObject screen=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("menu","Menu","menu",screen,screen,true)));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,text->CompletableFuture.completedFuture("نص"),events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(menuRow("Map",.25f),menuRow("Game",.32f),
                    menuRow("Store",.39f),menuRow("Help",.46f)));
            PhoneStability089Test.accept(areas,0,List.of());
            assertEquals(java.util.Set.of("menu"),PhoneStability089Test.visible(events));
            Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(280));
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
        }
    }

    private static PhoneAreas.Row row(String text,float top){
        return new PhoneAreas.Row(text,new RectF(.25f,top,.62f,top+.023f),"#222938","#FFFFFF",false);
    }
    private static PhoneAreas.Row menuRow(String text,float top){
        return new PhoneAreas.Row(text,new RectF(.12f,top,.23f,top+.023f),"#222938","#FFFFFF",false);
    }
}
