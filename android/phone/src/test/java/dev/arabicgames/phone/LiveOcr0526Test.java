package dev.arabicgames.phone;

import android.graphics.RectF;
import android.view.View;
import android.widget.FrameLayout;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CompletableFuture;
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
public class LiveOcr0526Test {
    @Test public void progressScreenAcceptsTheExactOcrVariantsInTheLog(){
        List<PhoneAreas.Row> raw=List.of(row("JASON&LUCIA",.34f,.04f,.42f),
                row("MAPBRIEF",.46f,.04f,.54f),row("PROGRESS",.56f,.04f,.62f),
                row("STATS",.02f,.79f,.07f),row("VEHICLES",.29f,.79f,.40f),
                row("WEAPONS",.55f,.79f,.65f),row("ANIMALS",.82f,.79f,.96f));
        List<PhoneAreas.Row> parsed=MenuEvidence.select(MenuEvidence.splitTabs(raw,r->r.box),r->r.box);
        assertTrue(parsed.stream().anyMatch(r->r.source.equals("Statistics")));
        assertTrue(parsed.stream().anyMatch(r->r.source.equals("Brief")));
        assertTrue(parsed.stream().anyMatch(r->r.source.equals("ANIMALS")));
        assertTrue(parsed.stream().anyMatch(r->r.source.equals("Jason & Lucia")));
        assertEquals("الإحصائيات",MenuEvidence.readyCheat("Statistics"));
    }

    @Test public void selectedControlsProduceVisibleNativeLabels()throws Exception{
        var context=RuntimeEnvironment.getApplication();
        context.getSharedPreferences("reading",0).edit().clear().commit();
        JSONObject source=ReadingCards.box(.62,.65,1,1);
        var card=ReadingCards.card("controls","Controls","controls",source,source,true);
        ReadingCards.save(context,new JSONArray().put(card));
        List<JSONObject> events=new ArrayList<>();
        try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("ترجمة"),events::add,null)){
            PhoneStability089Test.accept(areas,0,List.of(row("RECENTER",.47f,.2f,.81f),
                    row("2DVIEW",.54f,.32f,.83f),row("ADDMARKER",.50f,.44f,.88f),
                    row("SETDESTINATION",.47f,.56f,.89f),row("CLOSEMENU",.50f,.68f,.89f)));
            assertFalse(events.isEmpty());
            var layer=new AreaCaptionLayer(context);
            layer.measure(View.MeasureSpec.makeMeasureSpec(1280,View.MeasureSpec.EXACTLY),
                    View.MeasureSpec.makeMeasureSpec(720,View.MeasureSpec.EXACTLY));
            layer.layout(0,0,1280,720);
            layer.apply(events.get(events.size()-1));
            assertEquals(1,layer.getChildCount());
            FrameLayout outer=(FrameLayout)layer.getChildAt(0);
            assertTrue(((FrameLayout)outer.getChildAt(0)).getChildCount()>=2);
        }
    }

    @Test public void auxiliaryReadsLeaveTimeForDialogueEvenWithQueuedCards(){
        assertFalse(CaptureService.xboxAreaDue(1200,1000,false));
        assertTrue(CaptureService.xboxAreaDue(1320,1000,false));
        assertFalse(CaptureService.xboxAreaDue(1500,1000,true));
        assertTrue(CaptureService.xboxAreaDue(1660,1000,true));
    }

    @Test public void paddleDeadlinePreservesFastResultsAndIgnoresLateResults()throws Exception{
        var good=new com.google.android.gms.tasks.TaskCompletionSource<String>();
        var fallbacks=new java.util.concurrent.atomic.AtomicInteger();
        java.util.function.Supplier<com.google.android.gms.tasks.Task<String>> fallback=()->{
            fallbacks.incrementAndGet();
            return com.google.android.gms.tasks.Tasks.forResult("ML Kit");
        };
        var fast=OcrReaders.withDeadline(good.getTask(),2000,fallback,()->{},()->{});
        good.setResult("PaddleOCR");
        assertEquals("PaddleOCR",fast.getResult());
        assertEquals(0,fallbacks.get());
        var delayed=new com.google.android.gms.tasks.TaskCompletionSource<String>();
        var result=new java.util.concurrent.CompletableFuture<String>();
        OcrReaders.withDeadline(delayed.getTask(),25,fallback,()->{},()->{})
                .addOnSuccessListener(Runnable::run,result::complete);
        assertEquals("ML Kit",result.get(3,java.util.concurrent.TimeUnit.SECONDS));
        delayed.setResult("PaddleOCR");
        assertEquals("ML Kit",result.getNow(""));
        assertEquals(1,fallbacks.get());
    }

    private static PhoneAreas.Row row(String text,float left,float y,float right){
        return new PhoneAreas.Row(text,new RectF(left,y,right,y+.025f),"#242424","#FFFFFF",false);
    }
}
