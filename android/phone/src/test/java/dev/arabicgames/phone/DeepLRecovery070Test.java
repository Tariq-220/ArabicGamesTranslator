package dev.arabicgames.phone;
import static org.junit.Assert.*;
import fi.iki.elonen.NanoHTTPD;import org.junit.Test;import java.util.*;import java.util.concurrent.atomic.AtomicInteger;
public class DeepLRecovery070Test {
 private static AiPreferences.Config config(){return new AiPreferences.Config("deepl","auto","GTA6","fake-key:fx",true);}
 @Test public void Fast503RetriesTheSameDialogueOnce()throws Exception{
  AtomicInteger calls=new AtomicInteger();List<String> bodies=new ArrayList<>();NanoHTTPD server=new NanoHTTPD("127.0.0.1",0){public Response serve(IHTTPSession s){try{Map<String,String> files=new HashMap<>();s.parseBody(files);bodies.add(files.get("postData"));}catch(Exception e){throw new AssertionError(e);}return calls.incrementAndGet()==1?newFixedLengthResponse(Response.Status.SERVICE_UNAVAILABLE,"text/plain","unavailable"):newFixedLengthResponse(Response.Status.OK,"application/json","{\"translations\":[{\"text\":\"ابق هنا.\"}]}");}};server.start();
  try{assertEquals("ابق هنا.",AiClient.send(config(),"Stay here.",Collections.emptyList(),"http://127.0.0.1:"+server.getListeningPort()+"/translate"));assertEquals(2,calls.get());assertEquals(bodies.get(0),bodies.get(1));}finally{server.stop();}
 }
 @Test public void ExplicitRetryAfterDoesNotTriggerImmediateRetries()throws Exception{
  AtomicInteger calls=new AtomicInteger();NanoHTTPD server=new NanoHTTPD("127.0.0.1",0){public Response serve(IHTTPSession s){calls.incrementAndGet();Response r=newFixedLengthResponse(Response.Status.SERVICE_UNAVAILABLE,"text/plain","unavailable");r.addHeader("Retry-After","5");return r;}};server.start();
  try{try{AiClient.send(config(),"Stay here.",Collections.emptyList(),"http://127.0.0.1:"+server.getListeningPort()+"/translate");fail();}catch(AiClient.Failure error){assertFalse(error.fastRetry);assertEquals(503,error.status);assertTrue(error.retryMs>=5000);}assertEquals(1,calls.get());}finally{server.stop();}
 }
 @Test public void KeyQuotaAndTimeoutPoliciesAreNotFastRetries(){assertFalse(AiClient.failure(403).fastRetry);assertFalse(AiClient.failure(429).fastRetry);assertFalse(AiClient.failure(456).fastRetry);assertTrue(AiClient.failure(503).fastRetry);}
}
