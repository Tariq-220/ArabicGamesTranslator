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
    @Test public void visibleMapClearsOnFirstChangedFrameBeforeAnotherOcrResult()throws Exception{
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
            tick(140);
            areas.offer(changed);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
            tick(240);
            areas.offer(changed);
            assertTrue(PhoneStability089Test.visible(events).isEmpty());
        } finally {original.recycle();changed.recycle();}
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
            tick(140);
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

    @Test public void wakeFromNotificationKeepsTheLockedSessionAndSlowerCapture(){
        assertTrue(XboxActivity.lockSurface(false,false));
        assertTrue(XboxActivity.lockSurface(true,true));
        assertFalse(XboxActivity.lockSurface(true,false));
        assertEquals(180,XboxActivity.playbackDelay(83,true));
        assertEquals(83,XboxActivity.playbackDelay(83,false));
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
