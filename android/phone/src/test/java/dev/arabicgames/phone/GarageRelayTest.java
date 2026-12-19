// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.graphics.RectF;
import java.util.ArrayList;
import java.util.List;
import org.json.JSONArray;
import org.json.JSONObject;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class GarageRelayTest {
    @Test public void firstConfirmedWorkshopFrameRelaysBesideAndAboveCellsWithoutAProvider()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        JSONObject full=ReadingCards.box(0,0,1,1);
        for(String placement:List.of("beside","above")){
            JSONObject card=ReadingCards.card("menu","Garage fixture","menu",full,full,true)
                    .put("labelPlacement",placement).put("labelSide","right");
            ReadingCards.save(context,new JSONArray().put(card));
            var payloads=new ArrayList<JSONObject>();
            try(PhoneAreas areas=new PhoneAreas(context,source->{throw new AssertionError("Expected local glossary");},
                    payloads::add,null)){
                // Exercise full-frame menu geometry, as set by offer() after cropping.
                List<?> states=org.robolectric.util.ReflectionHelpers.getField(areas,"states");
                org.robolectric.util.ReflectionHelpers.setField(states.get(0),"captureWidth",1920);
                org.robolectric.util.ReflectionHelpers.setField(states.get(0),"captureHeight",1080);
                DetectionParity070Test.accept(areas,List.of(row("Leonida Auto World",.024f,.047f,.186f),
                    row("Services",.031f,.105f,.099f),row("Stolen Vehicles",.115f,.105f,.221f),
                    row("Repair",.031f,.22f,.094f),row("Respray",.031f,.30f,.103f),
                    row("Register",.031f,.38f,.110f),row("Sell",.031f,.46f,.069f)));
                assertFalse(payloads.isEmpty());
                var cells=payloads.get(payloads.size()-1).getJSONObject("panel").getJSONArray("cells");
                JSONObject repair=null;
                for(int i=0;i<cells.length();i++)if("Repair".equals(cells.getJSONObject(i).getString("source")))repair=cells.getJSONObject(i);
                assertNotNull(repair);
                assertEquals("إصلاح",repair.getString("text"));
                var target=repair.getJSONObject("box");
                if("above".equals(placement))assertTrue(target.getDouble("bottom")<.22);
                else assertTrue(target.getDouble("left")>.094);
                assertEquals(placement,ReadingCards.load(context).getJSONObject(0).getString("labelPlacement"));
            }
        }
    }
    @Test public void acceptedMenuPageWithoutDrawableLabelsClearsOldMenuImmediately()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        JSONObject full=ReadingCards.box(0,0,1,1);
        ReadingCards.save(context,new JSONArray().put(ReadingCards.card("menu","Garage fixture","menu",full,full,true)));
        var payloads=new ArrayList<JSONObject>();
        try(PhoneAreas areas=new PhoneAreas(context,source->new java.util.concurrent.CompletableFuture<>(),payloads::add,null)){
            List<?> states=org.robolectric.util.ReflectionHelpers.getField(areas,"states");
            Object state=states.get(0);
            org.robolectric.util.ReflectionHelpers.setField(state,"captureWidth",1920);
            org.robolectric.util.ReflectionHelpers.setField(state,"captureHeight",1080);
            DetectionParity070Test.accept(areas,List.of(row("Leonida Auto World",.024f,.047f,.186f),
                  row("Services",.031f,.105f,.099f),row("Stolen Vehicles",.115f,.105f,.221f),
                  row("Repair",.031f,.22f,.094f),row("Respray",.031f,.30f,.103f),
                  row("Register",.031f,.38f,.110f),row("Sell",.031f,.46f,.069f)));
            assertEquals(java.util.Set.of("menu"),PhoneStability089Test.visible(payloads));

            // OCR accepted a different menu with an untranslated label. Keep its
            // OCR state and future translation, not the outgoing garage payload.
            var newRows=new ArrayList<>(List.of(row("Other Selection",.05f,.25f,.16f)));
            org.robolectric.util.ReflectionHelpers.setField(state,"rows",newRows);
            var publish=PhoneAreas.class.getDeclaredMethod("publish",state.getClass());
            publish.setAccessible(true);
            publish.invoke(areas,state);
            JSONObject clear=payloads.get(payloads.size()-1);
            assertEquals("menu",clear.getString("id"));
            assertTrue(clear.getBoolean("clear"));
            assertTrue(PhoneStability089Test.visible(payloads).isEmpty());
            assertEquals(newRows,org.robolectric.util.ReflectionHelpers.getField(state,"rows"));
            assertNull(org.robolectric.util.ReflectionHelpers.getField(state,"lastPayload"));
        }
    }
    private static PhoneAreas.Row row(String label,float l,float t,float r){
        return new PhoneAreas.Row(label,new RectF(l,t,r,t+.02f),"#343743","#FFFFFF",false);
    }
}
