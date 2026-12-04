// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import org.junit.Test;import org.junit.runner.RunWith;import org.robolectric.RobolectricTestRunner;import org.robolectric.RuntimeEnvironment;import org.robolectric.annotation.Config;import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=32)
public class VideoFont085Test{
 @Test public void fontUsesVideoPixelsAndHonoursSmallChanges(){var c=RuntimeEnvironment.getApplication();assertEquals(32,CaptionVisual.previewSize(c,1920,32),.01);assertEquals(8,CaptionVisual.previewSize(c,480,32),.01);assertEquals(4,CaptionVisual.previewSize(c,480,16),.01);assertTrue(CaptionVisual.previewSize(c,480,12)<CaptionVisual.previewSize(c,480,16));}
}
