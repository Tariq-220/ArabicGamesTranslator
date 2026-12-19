package dev.arabicgames.phone;
import org.junit.*;import org.json.*;import java.io.*;import java.util.concurrent.*;import static org.junit.Assert.*;
public class PipelineLog090Test{
 static File file()throws Exception{File f=File.createTempFile("pipeline-090-",".json");f.delete();return f;}
 @Test public void boundedEventsRetainFailuresAndReloadWithoutAnyProviderConfiguration()throws Exception{File f=file();PipelineLog log=new PipelineLog(f,()->true);for(int i=0;i<450;i++)log.record("dialogue","selected","تمت القراءة","line "+i,"",new JSONObject().put("key","must-not-be-stored"));log.record("notice","request_failed","فشل الطلب","message","",PipelineLog.failure(new AiClient.Failure("never log this message dummy-key",429,15000)));log.flush();JSONArray events=new PipelineLog(f,()->true).snapshot();assertEquals(400,events.length());assertEquals("request_failed",events.getJSONObject(399).getString("stage"));assertFalse(events.toString().contains("dummy-key"));assertFalse(events.toString().contains("must-not-be-stored"));}
 @Test public void repeatingFramesAreCollapsedEvenWhenStageEventsAreInterleaved()throws Exception{PipelineLog log=new PipelineLog(file(),()->true);for(int i=0;i<30;i++){log.record("dialogue","ocr_count","قراءة","","",null);log.record("dialogue","ocr_selection","نص مرفوض","BACK","",null);log.record("dialogue","card_state","خارج المنطقة","","",null);}assertEquals(3,log.snapshot().length());assertEquals(30,log.snapshot().getJSONObject(1).getInt("repeats"));}
 @Test public void disablingHistoryAlsoDisablesDiagnosticTextStorage()throws Exception{PipelineLog log=new PipelineLog(file(),()->false);log.record("dialogue","ocr","قراءة","private line","",null);assertEquals(0,log.snapshot().length());}
 @Test public void slowDiagnosticDiskCannotBlockFrameProcessing()throws Exception{CountDownLatch started=new CountDownLatch(1),release=new CountDownLatch(1);PipelineLog log=new PipelineLog(file(),()->true,(file,text)->{started.countDown();try{release.await(3,TimeUnit.SECONDS);}catch(InterruptedException e){throw new IOException(e);}});log.record("dialogue","ocr","قراءة","first","",null);ExecutorService worker=Executors.newSingleThreadExecutor();try{Future<?> flush=worker.submit(()->{try{log.flush();}catch(Exception e){throw new RuntimeException(e);}});assertTrue(started.await(2,TimeUnit.SECONDS));Future<?> read=workerFor(log);read.get(500,TimeUnit.MILLISECONDS);release.countDown();flush.get(3,TimeUnit.SECONDS);}finally{release.countDown();worker.shutdownNow();}}
 @Test public void exportsSeparateReaderMeasurementsAndRecordsFallback()throws Exception{
  PipelineLog log=new PipelineLog(file(),()->true);
  log.record("menu","ocr_count","قراءة","","",new JSONObject().put("ocr_requested","PaddleOCR").put("ocr_reader","PaddleOCR").put("ocr_ms",430));
  log.record("menu","ocr_count","قراءة","","",new JSONObject().put("ocr_requested","PaddleOCR").put("ocr_reader","ML Kit").put("ocr_ms",89));
  JSONArray events=log.snapshot();
  assertEquals(2,events.length());
  assertEquals("PaddleOCR",events.getJSONObject(0).getString("ocr_reader"));
  assertEquals("PaddleOCR",events.getJSONObject(1).getString("ocr_requested"));
  assertEquals("ML Kit",events.getJSONObject(1).getString("ocr_reader"));
  assertEquals(89,events.getJSONObject(1).getInt("ocr_ms"));
 }
 @Test public void slowOcrAndXboxMeasurementsKeepTheirOwnValuesAndLockState()throws Exception{
  PipelineLog log=new PipelineLog(file(),()->true);
  log.record("dialogue","ocr_timing","قارئ الحوار","","",new JSONObject()
      .put("ocr_queue_ms",95).put("ocr_run_ms",432).put("ocr_prior_ms",0).put("ocr_reader","ML Kit"));
  log.record("dialogue","xbox_screen_state","التقاط Xbox","","",new JSONObject()
      .put("locked_capture",true).put("screen_interactive",false));
  for(int ms:new int[]{205,296})log.record("dialogue","xbox_frame_timing","إطار Xbox","","",new JSONObject()
      .put("bridge_roundtrip_ms",ms).put("frame_age_ms",155).put("locked_capture",true).put("private_field","skip"));
  JSONArray events=log.snapshot();
  assertEquals(4,events.length());
  assertEquals(95,events.getJSONObject(0).getInt("ocr_queue_ms"));
  assertEquals(432,events.getJSONObject(0).getInt("ocr_run_ms"));
  assertEquals(0,events.getJSONObject(0).getInt("ocr_prior_ms"));
  assertTrue(events.getJSONObject(1).getBoolean("locked_capture"));
  assertFalse(events.getJSONObject(1).getBoolean("screen_interactive"));
  assertEquals(205,events.getJSONObject(2).getInt("bridge_roundtrip_ms"));
  assertEquals(296,events.getJSONObject(3).getInt("bridge_roundtrip_ms"));
  assertEquals(155,events.getJSONObject(3).getInt("frame_age_ms"));
  assertFalse(events.getJSONObject(3).has("private_field"));
 }
 static Future<?> workerFor(PipelineLog log){CompletableFuture<Void> f=new CompletableFuture<>();Thread t=new Thread(()->{try{log.record("dialogue","selected","قراءة","second","",null);f.complete(null);}catch(Throwable e){f.completeExceptionally(e);}});t.setDaemon(true);t.start();return f;}
}
