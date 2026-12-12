// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import static org.junit.Assert.*;

import org.junit.Test;

public class GameTipTest {
    @Test public void panelFollowsTheSelectedSide() {
        assertEquals(.57, GameTip.top(.34, .55, .14, .02, false), .001);
        assertEquals(.18, GameTip.top(.34, .55, .14, .02, true), .001);
    }

    @Test public void panelStaysOnScreenNearEdges() {
        assertEquals(.29, GameTip.top(.01, .27, .14, .02, true), .001);
        assertEquals(.64, GameTip.top(.80, .99, .14, .02, false), .001);
        assertEquals(-1, GameTip.top(.03, .94, .30, .02, false), .001);
    }

    @Test public void knownTipIgnoresOcrLineBreaksAndPunctuation() {
        assertEquals(GameTip.known("Missing will impact your score. Use combat focus to highlight targets and line up your shot."),
                GameTip.known("Missing will impact your score\nUse combat focus to highlight targets\nand line up your shot"));
        assertNotNull(GameTip.known("Missing will impact your score. Use combat focus to highlight targets and line up your shot."));
        assertNull(GameTip.known("Missing will impact your score"));
    }
}
