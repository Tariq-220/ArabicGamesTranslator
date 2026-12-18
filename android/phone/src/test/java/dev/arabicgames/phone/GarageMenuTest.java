// SPDX-License-Identifier: AGPL-3.0-only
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
public class GarageMenuTest {
    private static PhoneAreas.Row row(String label,float left,float top,float right){
        return new PhoneAreas.Row(label,new RectF(left,top,right,top+.022f),"#343743","#FFFFFF",false);
    }
    @Test public void workshopSelectsExactSidebarActionsAndTabsWithoutPosterOrVehicleStats(){
        List<PhoneAreas.Row> frame=List.of(
                row("Leonida Auto World",.025f,.044f,.18f),
                row("L1 Services Stolen Vehicles R1",.022f,.107f,.255f),
                row("Repair",.028f,.218f,.095f),row("Respray",.027f,.281f,.11f),
                row("Register",.031f,.354f,.12f),row("Sell",.030f,.427f,.078f),
                row("Repairs engine and collision damage.",.045f,.846f,.282f),
                row("NOTICE",.31f,.168f,.39f),row("Speed 7.0",.66f,.655f,.88f));
        var rows=MenuEvidence.select(MenuEvidence.splitTabs(frame,r->r.box),r->r.box);
        assertEquals(List.of("Services","Stolen Vehicles","Repairs engine and collision damage.",
                "Repair","Respray","Register","Sell"),rows.stream().map(r->r.source).toList());
        assertEquals("إعادة الطلاء",MenuEvidence.readyGarage("Respray"));
        assertEquals("بيع",MenuEvidence.readyGarage("Sell"));
        assertNull(MenuEvidence.readyGarage("Coquette D10"));
        assertTrue(MenuEvidence.menuGlyph("R1"));
    }
    @Test public void singleStreetSignAndScatteredActionsAreNotAGarageMenu(){
        assertTrue(MenuEvidence.select(List.of(row("Repair",.025f,.23f,.10f)),r->r.box).isEmpty());
        assertTrue(MenuEvidence.select(List.of(row("Repair",.025f,.23f,.10f),row("Respray",.19f,.31f,.28f),
                row("Register",.025f,.39f,.10f),row("Sell",.18f,.47f,.26f)),r->r.box).isEmpty());
    }
    @Test public void besideAndAboveDoNotCoverTheEnglishOrLock(){
        RectF original=new RectF(30,190,82,210),lock=new RectF(205,179,275,221);
        List<RectF> obstacles=List.of(original,lock);
        RectF beside=LabelPlacement.fit(original,95,25,1000,600,false,"right",obstacles);
        RectF above=LabelPlacement.fit(original,95,25,1000,600,false,"above",obstacles);
        assertNotNull(beside);assertNotNull(above);
        assertTrue(beside.left>original.right && beside.right<lock.left);
        assertTrue(above.bottom<original.top);
        assertFalse(RectF.intersects(above,lock));
    }
}
