// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import org.junit.Test;import static org.junit.Assert.*;import java.io.*;import java.util.concurrent.*;import java.util.concurrent.atomic.AtomicReference;
public class HistoryLatency086Test {
 @Test public void missingOcrPeriodCanReuseMemoryWithoutChangingAQuestion()throws Exception{
  File file=new File(java.nio.file.Files.createTempDirectory("punctuation-memory").toFile(),"history.json");
  DialogueStore store=new DialogueStore(file);
  store.rememberArea("GTA6","Meet with Abe.","قابل آبي.");
  assertEquals("قابل آبي.",store.remembered("GTA6","Meet with Abe"));
  assertNull(store.remembered("GTA6","Meet with Abe?"));
  store.rememberArea("GTA6","Meet with Abe!","اذهب لمقابلة آبي!");
  assertNull(store.remembered("GTA6","Meet with Abe"));
  store.flush();
 }
 @Test public void windowsComparisonRowsAreReusedAcrossRestart()throws Exception{
  File file=new File(java.nio.file.Files.createTempDirectory("windows-history").toFile(),"history.json");
  DialogueStore store=new DialogueStore(file);
  String record=new org.json.JSONObject().put("Game","Grand Theft Auto VI").put("English","Meet with Abe")
      .put("Arabic","قابل آبي").put("AreaId","map").toString();
  try(BufferedReader reader=new BufferedReader(new StringReader(record+"\n"+record+"\n{invalid}\n"))){
   assertEquals(1,store.importWindowsHistory(reader));
  }
  store.flush();
  assertEquals("قابل آبي",new DialogueStore(file).remembered("GTA6","Meet with Abe"));
 }
 @Test public void stalledHistoryDiskDoesNotBlockLiveReadingAndLatestSnapshotIsRetained()throws Exception{
  File folder=java.nio.file.Files.createTempDirectory("history-latency").toFile();CountDownLatch writing=new CountDownLatch(1),release=new CountDownLatch(1);AtomicReference<String> saved=new AtomicReference<>();DialogueStore store=new DialogueStore(new File(folder,"history.json"),(file,json)->{writing.countDown();try{if(!release.await(4,TimeUnit.SECONDS))throw new IOException("Test disk timed out");}catch(InterruptedException e){throw new IOException(e);}saved.set(json);});
  ExecutorService reader=Executors.newSingleThreadExecutor();try{store.add("GTA6","subtitles","Jason: Move!","جيسون: تحرك!","test");assertTrue(writing.await(2,TimeUnit.SECONDS));Future<String> lookup=reader.submit(()->store.reviewed("GTA6","Lucia: Wait!"));assertNull("OCR lookup must not wait for history disk",lookup.get(500,TimeUnit.MILLISECONDS));store.add("GTA6","subtitles","Lucia: Wait!","لوسيا: انتظر!","test");release.countDown();store.flush();assertTrue(saved.get().contains("Lucia: Wait!"));}finally{release.countDown();reader.shutdownNow();}
 }
}
