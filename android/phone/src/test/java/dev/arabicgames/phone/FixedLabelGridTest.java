package dev.arabicgames.phone;

import static org.junit.Assert.*;
import org.junit.Test;

public class FixedLabelGridTest {
    @Test public void fillsStoreAndSettingsFromAConfirmedPauseMenu() {
        FixedLabelGrid grid = FixedLabelGrid.identify(
                new float[]{.26f, .33f, Float.NaN, .47f, .54f, Float.NaN}, .035, .12);
        assertNotNull(grid);
        assertEquals(.40, grid.center(2), .001);
        assertEquals(.61, grid.center(5), .001);
    }

    @Test public void rejectsSparseAnchorsAndIrregularGameplayText() {
        assertNull(FixedLabelGrid.identify(new float[]{.2f, Float.NaN, .4f}, .035, .12));
        assertNull(FixedLabelGrid.identify(new float[]{.2f, .24f, .39f, .47f}, .035, .12));
    }
}
