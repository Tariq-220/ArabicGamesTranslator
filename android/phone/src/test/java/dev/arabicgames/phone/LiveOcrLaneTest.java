// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import static org.junit.Assert.*;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.atomic.AtomicReference;
import org.junit.Test;

public class LiveOcrLaneTest {
 @Test public void savedDialogueReadingCanJumpQueuedAreasButCannotStarveThem(){
  var lane=new LiveOcrLane();
  var order=new ArrayList<String>();
  var active=new AtomicReference<Runnable>();
  lane.offer(false,done->{order.add("active area");active.set(done);});
  lane.offer(false,done->{order.add("queued area");done.run();});
  lane.offer(true,done->{order.add("dialogue 1");done.run();});
  lane.offer(true,done->{order.add("dialogue 2");done.run();});
  lane.offer(true,done->{order.add("dialogue 3");done.run();});
  assertEquals(List.of("active area"),order);
  active.get().run();
  active.get().run();
  assertEquals(List.of("active area","dialogue 1","dialogue 2","queued area","dialogue 3"),order);
 }

 @Test public void synchronousFailureDoesNotKeepLaneLocked(){
  var lane=new LiveOcrLane();
  try{
   lane.offer(true,done->{throw new IllegalStateException("test failure");});
   fail("expected start failure");
  }catch(IllegalStateException expected){assertEquals("test failure",expected.getMessage());}
  var calls=new ArrayList<String>();
  lane.offer(false,done->{calls.add("area resumes");done.run();});
  assertEquals(List.of("area resumes"),calls);
 }
}
