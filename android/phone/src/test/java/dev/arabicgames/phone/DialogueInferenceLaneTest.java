// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import static org.junit.Assert.*;
import java.util.List;
import java.util.concurrent.CopyOnWriteArrayList;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import org.junit.Test;

public class DialogueInferenceLaneTest {
 @Test public void waitingDialogueOvertakesCardsWithoutInterruptingTheActiveModel()throws Exception{
  DialogueInferenceLane lane=new DialogueInferenceLane();
  var order=new CopyOnWriteArrayList<String>();
  var active=new CountDownLatch(1);
  var finishActive=new CountDownLatch(1);
  try{
   lane.executeArea(()->{
    order.add("active card");
    active.countDown();
    try{finishActive.await();}catch(InterruptedException e){Thread.currentThread().interrupt();}
   });
   assertTrue(active.await(3,TimeUnit.SECONDS));
   lane.executeArea(()->order.add("queued card 1"));
   lane.executeArea(()->order.add("queued card 2"));
   lane.execute(()->order.add("dialogue 1"));
   lane.execute(()->order.add("dialogue 2"));
   assertEquals(List.of("active card"),order);
   finishActive.countDown();
   lane.shutdown();
   assertTrue(lane.awaitTermination(3,TimeUnit.SECONDS));
   assertEquals(List.of("active card","dialogue 1","dialogue 2","queued card 1","queued card 2"),order);
  }finally{finishActive.countDown();lane.shutdownNow();}
 }
 @Test public void areaWorkRunsWithoutDialogueAndSubmitPreservesExecutorContract()throws Exception{
  DialogueInferenceLane lane=new DialogueInferenceLane();
  var area=new CountDownLatch(1);
  try{
   lane.executeArea(area::countDown);
   assertTrue(area.await(3,TimeUnit.SECONDS));
   assertEquals("ok",lane.submit(()->"ok").get(3,TimeUnit.SECONDS));
  }finally{lane.shutdownNow();}
 }
}
