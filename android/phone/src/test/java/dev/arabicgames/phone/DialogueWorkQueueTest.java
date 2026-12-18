package dev.arabicgames.phone;
import org.junit.Test;import static org.junit.Assert.*;
public class DialogueWorkQueueTest {
 @Test public void RepliesAndReadyTranslationsRemainInOrder(){DialogueWorkQueue q=new DialogueWorkQueue();assertTrue(q.offer("Jason: Wait here.",1,0,10));DialogueWorkQueue.Job first=q.take();assertTrue(q.offer("Lucia: No!",1,20,30));assertTrue(q.offer("Jason: Fine.",1,40,50,"حسنًا.","حزمة"));assertTrue(q.current(first));assertNull(q.take());q.finish(first);DialogueWorkQueue.Job second=q.take();assertEquals("Lucia: No!",second.source);q.finish(second);DialogueWorkQueue.Job third=q.take();assertEquals("Jason: Fine.",third.source);assertEquals("حسنًا.",third.ready);}
 @Test public void DuplicateReadsDoNotConsumeReplySlotsAndResetCancelsOldGeneration(){DialogueWorkQueue q=new DialogueWorkQueue();q.offer("Wait here.",1,0,10);DialogueWorkQueue.Job first=q.take();assertFalse(q.offer("Wait here.",1,20,30));assertTrue(q.offer("No!",1,40,50));q.reset();assertFalse(q.current(first));q.finish(first);assertNull(q.take());assertTrue(q.offer("A new reply.",2,60,70));assertEquals(2,q.take().generation);}
 @Test public void liveQueueKeepsDistinctRepliesInOrderWithinItsBoundedWindow(){
  DialogueWorkQueue q=new DialogueWorkQueue();
  q.offer("First reply.",1,0,10);
  DialogueWorkQueue.Job running=q.takeForLive(20);
  q.offer("Older queued reply.",1,500,520);
  q.offer("Latest reply.",1,1850,1860);
  assertTrue(q.current(running));
  q.finish(running);
  DialogueWorkQueue.Job older=q.takeForLive(1900);
  assertEquals("Older queued reply.",older.source);
  q.finish(older);
  assertEquals("Latest reply.",q.takeForLive(1900).source);
 }
 @Test public void reservedLineCanExpireBehindAreaWorkWithoutBlockingTheNextFreshReply(){
  DialogueWorkQueue q=new DialogueWorkQueue();
  q.offer("Previously read reply.",1,0,50);
  DialogueWorkQueue.Job old=q.takeForLive(100);
  assertTrue(q.canStartLive(old,100,4500));

  // It was fresh at reservation; the shared executor did not reach it for 2.5 s.
  q.offer("Fresh changed dialogue.",1,2520,2530);
  assertFalse(q.canStartLive(old,2550,4500));
  q.finish(old);
  DialogueWorkQueue.Job fresh=q.takeForLive(2550);
  assertEquals("Fresh changed dialogue.",fresh.source);
  assertTrue(q.canStartLive(fresh,2550,4500));
 }

 @Test public void maximumCaptionAgeUsesCaptureTimeEvenForAnOtherwiseFreshQueueEntry(){
  DialogueWorkQueue q=new DialogueWorkQueue();
  q.offer("A new reply.",1,100,700);
  DialogueWorkQueue.Job job=q.takeForLive(950);
  assertTrue(q.canStartLive(job,1100,1000));
  assertFalse(q.canStartLive(job,1101,1000));
  q.reset();
  assertFalse(q.canStartLive(job,1100,1000));
 }

}
