package dev.arabicgames.phone;

import android.graphics.Bitmap;
import android.graphics.Color;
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
import org.robolectric.util.ReflectionHelpers;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class LiveTransitions0524Test {
    @Test public void visibleMapRenewsWithoutOcrAndClearsAfterConfirmedVisualChange()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
        JSONObject bounds=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("map","Map","map",bounds,bounds,true)));
        Bitmap original=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        Bitmap changed=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        original.eraseColor(Color.BLACK);
        changed.eraseColor(Color.BLACK);
        for(int y=33;y<58;y++)
            for(int x=120;x<325;x++)if(x%15<8)original.setPixel(x,y,Color.WHITE);
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("نص مترجم"),events::add,null)){
            Object state=((List<?>)ReflectionHelpers.getField(areas,"states")).get(0);
            var accept=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class,Bitmap.class);
            accept.setAccessible(true);
            accept.invoke(areas,state,0L,List.of(row("MEET WITH ABE",.20f,.1f,.50f,.15f),
                    row("Go to his office this evening.",.20f,.18f,.55f,.216f)),original);
            tick(240);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
            areas.offer(original);
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            long first=events.get(events.size()-1).getLong("revision");
            for(int i=0;i<30;i++){
                tick(240);
                areas.offer(original);
            }
            assertTrue(events.get(events.size()-1).getLong("revision")>first);
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            tick(240);
            areas.offer(changed);
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            tick(240);
            areas.offer(original);
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            tick(240);
            areas.offer(changed);
            tick(240);
            areas.offer(changed);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
        } finally {original.recycle();changed.recycle();}
    }

    @Test public void pendingOcrFromBeforeExitDoesNotResetTheFirstVisualMiss()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
        JSONObject bounds=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("map","Map","map",bounds,bounds,true)));
        Bitmap original=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        Bitmap changed=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        original.eraseColor(Color.BLACK);
        changed.eraseColor(Color.BLACK);
        for(int y=33;y<58;y++)for(int x=120;x<325;x++)if(x%15<8)original.setPixel(x,y,Color.WHITE);
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("نص مترجم"),events::add,null)){
            Object state=((List<?>)ReflectionHelpers.getField(areas,"states")).get(0);
            var accept=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class,Bitmap.class,long.class);
            accept.setAccessible(true);
            var rows=List.of(row("MEET WITH ABE",.20f,.1f,.50f,.15f),
                row("Go to his office this evening.",.20f,.18f,.55f,.216f));
            long capturedEpoch=ReflectionHelpers.getField(state,"visualEpoch");
            accept.invoke(areas,state,0L,rows,original,capturedEpoch);
            tick(240);areas.verifyFrame(original);
            assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
            tick(240);areas.verifyFrame(changed);
            assertTrue((Boolean)ReflectionHelpers.getField(state,"awaitingVisual"));
            accept.invoke(areas,state,0L,rows,original,capturedEpoch);
            assertTrue("An old OCR callback must not count as a current visual match",
                (Boolean)ReflectionHelpers.getField(state,"awaitingVisual"));
            tick(240);areas.verifyFrame(changed);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
        }finally{original.recycle();changed.recycle();}
    }

    @Test public void phoneHeaderExitRejectsOldOcrAndDoesNotIncreaseFullFrameCadence()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
        JSONObject bounds=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("phone","Phone","phone",bounds,bounds,true)
                .put("phoneGoneMs",650)));
        Bitmap chat=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        Bitmap scrolled=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        Bitmap gameplay=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        chat.eraseColor(Color.BLACK);scrolled.eraseColor(Color.BLACK);gameplay.eraseColor(Color.BLACK);
        for(int y=42;y<66;y++)for(int x=126;x<194;x++)if(x%8<4){
            chat.setPixel(x,y,Color.WHITE);scrolled.setPixel(x,y,Color.WHITE);
        }
        for(int y=105;y<260;y++)for(int x=25;x<270;x++)scrolled.setPixel(x,y,Color.WHITE);
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("نص مترجم"),events::add,null)){
            Object state=((List<?>)ReflectionHelpers.getField(areas,"states")).get(0);
            var accept=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class,Bitmap.class,long.class);
            accept.setAccessible(true);
            long epoch=ReflectionHelpers.getField(state,"visualEpoch");
            accept.invoke(areas,state,0L,PhoneStability089Test.chat(),chat,epoch);
            tick(300);
            assertEquals(java.util.Set.of("phone"),PhoneStability089Test.visible(events));
            tick(300);
            assertFalse("A phone witness uses frames captured for other work",areas.needsVisualFrame());
            areas.verifyFrame(scrolled);
            assertFalse((Boolean)ReflectionHelpers.getField(state,"awaitingVisual"));
            tick(300);areas.verifyFrame(gameplay);
            assertTrue((Boolean)ReflectionHelpers.getField(state,"awaitingVisual"));
            accept.invoke(areas,state,0L,PhoneStability089Test.chat(),chat,epoch);
            assertTrue("Pre-exit OCR must not reset phone scene evidence",
                (Boolean)ReflectionHelpers.getField(state,"awaitingVisual"));
            tick(300);areas.verifyFrame(gameplay);
            tick(500);
            assertEquals(java.util.Set.of("phone"),PhoneStability089Test.visible(events));
            tick(151);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
            assertTrue(events.get(events.size()-1).getBoolean("clear"));
        }finally{chat.recycle();scrolled.recycle();gameplay.recycle();}
    }

    @Test public void oneNegativeMapReadRequestsQuickConfirmationAndClearsWithoutAnotherOcr()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
        JSONObject bounds=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("map","Map","map",bounds,bounds,true)));
        Bitmap image=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        image.eraseColor(Color.BLACK);
        for(int y=33;y<58;y++)for(int x=120;x<325;x++)if(x%15<8)image.setPixel(x,y,Color.WHITE);
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("نص مترجم"),events::add,null)){
            Object state=((List<?>)ReflectionHelpers.getField(areas,"states")).get(0);
            var accept=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class,Bitmap.class);
            accept.setAccessible(true);
            var interval=PhoneAreas.class.getDeclaredMethod("readInterval",state.getClass(),long.class);
            interval.setAccessible(true);
            for(int i=0;i<2;i++){
                long generation=ReflectionHelpers.getField(state,"generation");
                var rows=List.of(row("MEET WITH ABE",.20f,.1f,.50f,.15f),
                        row("Go to his office this evening.",.20f,.18f,.55f,.216f));
                accept.invoke(areas,state,generation,rows,image);
                tick(240);areas.verifyFrame(image);
                assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
                assertTrue(areas.blocksDialogue());
                PhoneStability089Test.accept(areas,0,List.of());
                assertTrue((Integer)interval.invoke(areas,state,android.os.SystemClock.elapsedRealtime())<=400);
                tick(225);
                assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
                if(i==0){ // A valid read during the bounded grace prevents flicker.
                    accept.invoke(areas,state,generation,List.of(row("MEET WITH ABE",.20f,.1f,.50f,.15f),
                            row("Go to his office this evening.",.20f,.18f,.55f,.216f)),image);
                    tick(300);
                    assertEquals(java.util.Set.of("map"),PhoneStability089Test.visible(events));
                }else{
                    tick(300); // The OCR lane never returned a second result.
                    assertTrue(PhoneStability089Test.visible(events).isEmpty());
                    assertFalse(areas.blocksDialogue());
                }
            }
        }finally{image.recycle();}
    }

    @Test public void aMapTranslationReturningAfterExitIsNeverPublished()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        context.getSharedPreferences("area-memory",0).edit().clear().commit();
        JSONObject bounds=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("map","Map","map",bounds,bounds,true)));
        Bitmap original=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        Bitmap changed=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
        original.eraseColor(Color.BLACK);
        changed.eraseColor(Color.BLACK);
        for(int y=33;y<58;y++)
            for(int x=120;x<325;x++)if(x%15<8)original.setPixel(x,y,Color.WHITE);
        List<JSONObject> events=new ArrayList<>();
        var pending=new CompletableFuture<String>();
        try(PhoneAreas areas=new PhoneAreas(context,s->pending,events::add,null)){
            Object state=((List<?>)ReflectionHelpers.getField(areas,"states")).get(0);
            var accept=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class,Bitmap.class);
            accept.setAccessible(true);
            accept.invoke(areas,state,0L,List.of(row("MEET WITH ABE",.20f,.1f,.50f,.15f),
                    row("Ask him to bring the test documents.",.20f,.18f,.55f,.216f)),original);
            tick(240);
            areas.offer(changed);
            pending.complete("اطلب منه إحضار المستندات.");
            assertTrue(events.isEmpty());
            tick(240);
            areas.offer(changed);
            assertTrue(events.isEmpty());
        } finally {original.recycle();changed.recycle();}
    }

    @Test public void cheatsRequireGameAnchorsAndGroupDescriptionsSeparately(){
        List<PhoneAreas.Row> raw=List.of(row("Progress / Cheats",.02f,.02f,.22f,.055f),
                row("Player",.04f,.07f,.09f,.09f),row("Raise Wanted Level",.05f,.32f,.22f,.34f),
                row("Raises your wanted level across the map.",.66f,.27f,.92f,.3f),
                row("To unlock: Lose a 3-star wanted level 50 times.",.66f,.36f,.96f,.39f));
        assertTrue(MenuEvidence.cheats(raw,r->r.box));
        assertFalse(MenuEvidence.cheats(raw.subList(2,5),r->r.box));
        var merged=MenuEvidence.splitTabs(List.of(row("Player Combat Spawn Vehicle Environment Screen Filters",
                .04f,.072f,.46f,.10f)),r->r.box);
        assertEquals(5,merged.size());
        assertTrue(MenuEvidence.cheats(merged,r->r.box));
        var selected=MenuEvidence.cheatRows(raw,r->r.box);
        assertEquals(2,selected.stream().filter(r->r.description).count());
        assertEquals("رفع مستوى المطلوبية",MenuEvidence.readyCheat("Raise Wanted Level"));
        assertNotNull(MenuEvidence.readyCheat("To unlock: Lose a 3-star wanted level 50 times."));
    }

    @Test public void parsesCheatLockIconsFromLogAndKeepsMatchingListRows(){
        var before=MenuEvidence.cheatRows(List.of(
                row("6 Golden Hour",.07f,.22f,.20f,.24f),
                row("a Powdered Sugar",.07f,.27f,.20f,.29f),
                row("a Pinhole",.07f,.32f,.20f,.34f),
                row("G Neon Jungle",.07f,.37f,.20f,.39f),
                row("Applies a golden filter with a widescreen aspect ratio.",.66f,.28f,.94f,.31f),
                row("COMPLETED",.66f,.87f,.75f,.89f)),r->r.box);
        assertEquals("Golden Hour",before.get(0).source);
        assertEquals("Neon Jungle",before.get(3).source);
        assertNotNull(MenuEvidence.readyCheat(before.get(0).source));
        assertFalse(before.stream().anyMatch(r->r.source.equals("COMPLETED")));
        var after=MenuEvidence.cheatRows(List.of(
                row("6 Golden Hour",.07f,.22f,.20f,.24f),
                row("a Powdered Sugar",.07f,.27f,.20f,.29f),
                row("To unlock: Spend 4 hours holding hands.",.66f,.33f,.94f,.36f)),r->r.box);
        MenuEvidence.retainCheatLabels(before,after,r->r.box);
        assertEquals(5,after.size());
        assertEquals(1,after.stream().filter(r->r.description).count());
        assertTrue(after.stream().anyMatch(r->r.source.equals("Pinhole")));
        var otherTab=MenuEvidence.cheatRows(List.of(row("6 Drunk",.07f,.22f,.20f,.24f)),r->r.box);
        MenuEvidence.retainCheatLabels(before,otherTab,r->r.box);
        assertEquals(1,otherTab.size());
        assertEquals("Drunk",otherTab.get(0).source);
    }

    @Test public void robberiesSidebarIsSuppressedWithoutRemovingItsTabsOrOtherMenus(){
        var tabs=List.of(row("Map",.47f,.025f,.51f,.05f),row("Brief",.53f,.025f,.58f,.05f));
        var robbery=new ArrayList<>(tabs);
        robbery.add(row("ROBBERIES",.03f,.095f,.16f,.12f));
        robbery.add(row("Fence Stolen Goods",.05f,.25f,.22f,.28f));
        assertEquals(List.of("Map","Brief"),MenuEvidence.select(robbery,r->r.box).stream().map(r->r.source).toList());
        var story=new ArrayList<>(tabs);
        story.add(row("STORY",.03f,.08f,.16f,.11f));
        story.add(row("OPTIONAL",.03f,.21f,.16f,.23f));
        story.add(row("Meet With Abe",.05f,.28f,.22f,.30f));
        story.add(row("Wait at the Cafe",.05f,.35f,.22f,.38f));
        assertTrue(MenuEvidence.select(story,r->r.box).stream().anyMatch(r->r.source.equals("Meet With Abe")));
    }

    @Test public void learningPersistsCardTranslationsWithoutReplacingReviewedText()throws Exception{
        var folder=java.nio.file.Files.createTempDirectory("area-session");
        var file=folder.resolve("history.json").toFile();
        var store=new DialogueStore(file);
        String source="Tap again to lower the volume";
        store.rememberArea("Grand Theft Auto VI",source,"اضغط مرة أخرى لخفض الصوت.");
        store.rememberArea("Grand Theft Auto VI",source,"اضغط زرًا آخر.");
        store.rememberArea("Grand Theft Auto VI","Select a mode","Select a mode");
        store.checkpoint();
        store.flush();
        var reopened=new DialogueStore(file);
        assertEquals("اضغط مرة أخرى لخفض الصوت.",reopened.remembered("Grand Theft Auto VI",source));
        assertNull(reopened.remembered("Red Dead Redemption 2",source));
        assertNull(reopened.remembered("Grand Theft Auto VI","Select a mode"));
    }

    @Test public void aTipGetsItsReadingTimeEvenIfTheSourceDisappearsWhileTranslating()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        JSONObject bounds=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("tip","Tip","tip",bounds,bounds,true)));
        List<JSONObject> events=new ArrayList<>();
        var pending=new CompletableFuture<String>();
        try(PhoneAreas areas=new PhoneAreas(context,text->pending,events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(
                row("Keep your eyes on the target",.1f,.18f,.4f,.205f),
                row("and then wait for the signal.",.1f,.212f,.4f,.237f)));
            tick(400);
            PhoneStability089Test.accept(areas,0,List.of());
            pending.complete("ابق عينيك على الهدف وانتظر الإشارة.");
            assertFalse(events.isEmpty());
            assertTrue(events.get(events.size()-1).getLong("duration")>=2400);
            tick(1000);
            PhoneStability089Test.accept(areas,0,List.of());
            assertEquals(java.util.Set.of("tip"),PhoneStability089Test.visible(events));
        }
    }

    @Test public void wakeFromNotificationKeepsTheLockedSessionAndSlowerCapture(){
        var context=RuntimeEnvironment.getApplication();
        assertTrue(ReadingOptions.keepXboxAtLock(context));
        context.getSharedPreferences("reading",0).edit().putBoolean("screenOffXbox",false).commit();
        assertFalse(ReadingOptions.keepXboxAtLock(context));
        assertTrue(XboxActivity.lockSurface(false,false));
        assertTrue(XboxActivity.lockSurface(true,true));
        assertFalse(XboxActivity.lockSurface(true,false));
        assertEquals(83,XboxActivity.playbackDelay(83,true));
        assertEquals(105,XboxActivity.playbackDelay(83,false));
        assertEquals(180,XboxActivity.playbackDelay(180,true));
        assertEquals(55,DialogueRegion.settle("Jason: We can take another road out of here",120));
        assertEquals(0,DialogueRegion.liveSettle("Jason: We can take another road out of here",120,true));
        assertEquals(120,DialogueRegion.settle("Jason: We can get out of here if",120));
    }

    private static PhoneAreas.Row row(String text,float left,float top,float right,float bottom){
        return new PhoneAreas.Row(text,new RectF(left,top,right,bottom),"#202020","#FFFFFF",false);
    }
    private static void tick(int ms){
        Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(ms));
    }
}
