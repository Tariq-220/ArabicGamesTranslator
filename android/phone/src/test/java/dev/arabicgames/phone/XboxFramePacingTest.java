// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import org.junit.Test;
import static org.junit.Assert.assertEquals;

public final class XboxFramePacingTest {
 @Test public void jpegAndBridgeTimeDoNotCostAnEntireAdditionalCaptureTick(){
  int interval=105;
  long firstRequest=1000,firstOcrStarted=1025,firstTick=firstRequest+interval;
  long remaining=XboxFramePacing.admissionWait(firstTick,firstOcrStarted,interval,false);
  assertEquals(25L,remaining);
  long nextTick=firstTick+XboxFramePacing.nextPoll(interval,0,remaining);
  assertEquals(1130L,nextTick);
  assertEquals(0L,XboxFramePacing.admissionWait(nextTick,firstOcrStarted,interval,false));
 }

 @Test public void retryChecksCannotExceedCapturePacingOrBusyLoop(){
  long busy=XboxFramePacing.admissionWait(1150,1000,105,true);
  assertEquals(50L,busy);
  assertEquals(50L,XboxFramePacing.nextPoll(105,0,busy));
  assertEquals(120L,XboxFramePacing.nextPoll(180,120,25));
  assertEquals(180L,XboxFramePacing.nextPoll(180,180,-1));
  assertEquals(8L,XboxFramePacing.nextPoll(105,0,1));
 }
}
