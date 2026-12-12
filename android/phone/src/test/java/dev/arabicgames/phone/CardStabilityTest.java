package dev.arabicgames.phone;

import android.graphics.RectF;
import java.util.List;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class CardStabilityTest {
    @Test public void horizontalButtonsKeepTheEnglishAndIconsVisible() {
        RectF photo = new RectF(710, 930, 810, 951);
        RectF select = new RectF(850, 931, 905, 953);
        RectF back = new RectF(935, 930, 974, 951);
        List<RectF> footer = List.of(photo, select, back);
        assertTrue(LabelPlacement.horizontalControls(footer, 1000));
        assertFalse(LabelPlacement.horizontalControls(List.of(photo,
                new RectF(710, 885, 810, 902),new RectF(710, 850, 810, 868)),1000));
        RectF result=LabelPlacement.fit(select,65,24,1000,1000,false,"above",footer);
        assertNotNull(result);
        assertTrue(result.bottom<select.top);
        assertEquals(select.centerX(),result.centerX(),.01);
        assertTrue(LabelPlacement.horizontalSlot(select,footer,1000)>65);
    }

    @Test public void thePartialPhoneAtTheEdgeCannotTakeOwnership() {
        assertTrue(PhoneMessageEvidence.clipped(List.of(new RectF(.6f,.1f,1,.2f),
                new RectF(.6f,.4f,.99f,.5f),new RectF(.2f,.7f,.8f,.8f))));
        assertFalse(PhoneMessageEvidence.clipped(List.of(new RectF(.08f,.1f,.92f,.2f),
                new RectF(.08f,.4f,.90f,.5f))));
    }

    @Test public void mapStoryListCanRenderWithoutReadingTheTabStrip() {
        List<PhoneAreas.Row> rows=List.of(item("STORY",.18f),item("Meet with Abe",.24f),
                item("OPTIONAL",.32f),item("Wait at the Cafe",.39f));
        assertEquals(rows,MenuEvidence.select(rows,row -> row.box));
    }

    private static PhoneAreas.Row item(String source,float y){
        return new PhoneAreas.Row(source,new RectF(.11f,y,.23f,y+.02f),"#17182D","#FFFFFF",false);
    }
}
