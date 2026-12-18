// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.*;import android.graphics.*;import android.os.*;import android.view.*;import android.widget.*;import fi.iki.elonen.NanoHTTPD;import org.json.*;import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;import org.robolectric.annotation.*;import org.robolectric.util.ReflectionHelpers;
import java.lang.reflect.*;import java.net.*;import java.nio.charset.StandardCharsets;import java.util.*;import java.util.concurrent.*;import java.util.concurrent.atomic.*;import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35)
public class DialogueFlow090Test {
 android.content.Context context;
 @Before public void reset()throws Exception{context=RuntimeEnvironment.getApplication();context.getSharedPreferences("reading",0).edit().clear().commit();context.getSharedPreferences("translation",0).edit().clear().commit();AiPreferences.clearSession();Status.arabic=Status.source=Status.observedOcr="";Status.areaCaptions.clear();CaptureService.current=null;PipelineLog.bind(context);PipelineLog.clear(context);DialogueStore.get(context).clear();}
 @After public void cleanup(){CaptureService.current=null;}
 static DialogueRegion.Line line(String text,int l,int t,int r,int b){return new DialogueRegion.Line(text,new Rect(l,t,r,b));}
 static DialogueRegion.Selection select(List<DialogueRegion.Line> lines,int w,int h,float[] roi,boolean strict){return DialogueRegion.select(lines,w,h,roi,strict,(text,box)->false);}
 @Test public void splitSpeakerAndSentenceAtTheSameBaselineStayTogether(){float[] roi={.1f,.79f,.8f,.11f};var s=select(List.of(line("Lucia:",5,10,75,30),line("The bicycle is behind the station.",85,9,650,31)),800,110,roi,false);assertEquals("Lucia: The bicycle is behind the station.",s.text);assertEquals(2,s.accepted);}
 @Test public void wrappedDialogueKeepsContinuationButNotTheObjectiveOrSideHud(){float[] roi={.1f,.62f,.8f,.35f};var s=select(List.of(line("Lucia: The purple bicycle",150,60,650,82),line("is behind the station.",180,87,660,109),line("Find the bicycle",150,250,650,275),line("BACK B",930,80,995,100)),1000,350,roi,false);assertEquals("Lucia: The purple bicycle\nis behind the station.",s.text);assertEquals(0,DialogueRegion.settle(s.text,120));}
 @Test public void recoveryRequiresASpeakerInsteadOfTreatingMapOrPhoneTextAsDialogue(){for(String text:List.of("SECURITY HIGH","TAKE VALUE $2,000","Jason","I will come meet you.")){var s=select(List.of(line(text,150,270,650,295)),800,410,DialogueRegion.RECOVERY,true);assertTrue(s.text.isEmpty());assertEquals("recovery_requires_speaker",s.reason);}}
 @Test public void lowerSubtitleOutsideSavedBoxIsRecoveredThenAnUnlabelledReplyIsAccepted(){float[] roi=DialogueRegion.RECOVERY;var s=select(List.of(line("Workers: Sure, fine.",180,350,650,375)),800,410,roi,true);assertEquals("Workers: Sure, fine.",s.text);float[] tracked=DialogueRegion.tracked(s,800,410,roi);assertNotNull(tracked);assertTrue(tracked[1]>.80);assertTrue(tracked[1]+tracked[3]<=1);var reply=select(List.of(line("It is whatever.",180,70,650,95)),800,140,tracked,false);assertEquals("It is whatever.",reply.text);}
 @Test public void fastWrappedDialogueUsesBothLinesWithoutChangingTheAuthoredRegion(){
  float[] original={.098f,.844f,.80f,.11f};
  float[] padded=DialogueRegion.paddedLiveBounds(original);
  assertTrue(padded[1]<.81f);
  assertEquals(.844f,original[1],.0001f);
  assertTrue(padded[1]+padded[3]<=.99501f);
  float[] custom={.55f,.40f,.44f,.13f};
  assertSame(custom,DialogueRegion.paddedLiveBounds(custom));
  var full=select(List.of(line("I think you should check",110,36,740,57),
      line("the station before dawn.",190,77,680,98)),870,185,padded,false);
  assertEquals("I think you should check\nthe station before dawn.",full.text);
  assertEquals(0,DialogueRegion.liveSettle(full,full.text,120,870,185,padded));
  var unfinished=select(List.of(line("I think you should check",110,36,740,57),
      line("the station before",190,77,680,98)),870,185,padded,false);
  assertEquals(120,DialogueRegion.liveSettle(unfinished,unfinished.text,120,870,185,padded));
 }
 @Test public void knownSceneLinesReplaceOneAnotherWithoutCallingDeepL()throws Exception{withProvider(200,(service,calls,relay)->{
  AiPreferences.prefs(context).edit().putString("game","Grand Theft Auto VI").commit();
  float[] roi=DialogueRegion.paddedLiveBounds(ReadingCards.primary(context));
  String first="Give me that. I'll put you in front of a judge.";
  var s=select(List.of(line(first,70,82,800,99)),870,185,roi,false);
  service.processRecognized(first,s,870,185,roi,SystemClock.elapsedRealtime(),0);
  assertTrue(Status.arabic.contains("قاض"));
  String thread="Your boyfriend's probably gonna have to do some time,";
  var full=select(List.of(line(thread,60,53,810,73),line("someone has to.",240,81,610,101)),870,185,roi,false);
  service.processRecognized(full.text,full,870,185,roi,SystemClock.elapsedRealtime(),0);
  assertTrue(Status.arabic.contains("السجن"));
  assertEquals(0,calls.get());
 });}
 @Test public void unlabelledClippingDoesNotReplaceThePreviousCompleteLineOrHideTheNextLine(){
  DialogueContinuity continuity=new DialogueContinuity();
  String full="We can wait behind the station tonight.";
  String clipped="We can wait behind the station";
  assertEquals(full,continuity.filter(full,100,0));
  assertEquals(full,continuity.filter(clipped,400,0));
  assertEquals(clipped,continuity.filter(clipped,650,0));
  assertEquals("Should we leave?",continuity.filter("Should we leave?",660,0));
 }
 @Test public void speakerAloneDoesNotCallTheTranslationProvider(){var s=select(List.of(line("Lucia:",5,10,75,30)),800,110,new float[]{.1f,.79f,.8f,.11f},false);assertTrue(s.text.isEmpty());assertEquals("speaker_without_body",s.reason);}
 @Test public void recoveryDoesNotPersistOverTheUsersSavedGeometry()throws Exception{var controller=Robolectric.buildService(CaptureService.class).create();try{
  CaptureService service=controller.get();CaptureService.current=service;float[] authored=ReadingCards.primary(context);org.robolectric.shadows.ShadowSystemClock.advanceBy(java.time.Duration.ofMillis(1700));service.processRecognized("BACK",new DialogueRegion.Selection("","outside_dialogue_region",1,0,null,false),800,110,authored,SystemClock.elapsedRealtime(),0);assertArrayEquals(DialogueRegion.RECOVERY,CaptureService.dialogueBounds(),.00001f);assertArrayEquals(authored,ReadingCards.primary(context),.00001f);assertTrue(PipelineLog.snapshot(context).toString().contains("outside_dialogue_region"));
 }finally{controller.destroy();}}
 @Test public void actualServiceSendsRecognizedDialogueThroughHttpThenRendersAndRelaysArabic()throws Exception{withProvider(200,(service,calls,relay)->{
  float[] roi=ReadingCards.primary(context);var selected=select(List.of(line("Lucia:",5,10,75,30),line("The purple bicycle is behind the station.",85,9,700,31)),800,110,roi,false);
  service.processRecognized("Lucia:\nThe purple bicycle is behind the station.",selected,800,110,roi,SystemClock.elapsedRealtime(),0);await(()->!Status.arabic.isEmpty());assertEquals(1,calls.get());assertTrue(Status.arabic.contains("الدراجة"));assertEquals(selected.text,Status.source);
  String diagnostics=PipelineLog.snapshot(context).toString();assertTrue(diagnostics.contains("displayed"));
  assertTrue(diagnostics.contains("publish_wait_ms"));assertTrue(diagnostics.contains("relay_ms"));JSONObject local=Status.areaCaptions.get("dialogue");assertNotNull(local);AreaCaptionLayer layer=new AreaCaptionLayer(context);PhoneRepair086Test.layout(layer,1280,720);layer.apply(local);assertTrue(layer.getChildCount()>0);assertTrue(((TextView)layer.getChildAt(0)).getText().toString().contains("الدراجة"));
  String url="http://127.0.0.1:"+relay.getListeningPort()+"/latest?code=12345678";JSONObject data=new JSONObject(new String(new URL(url).openStream().readAllBytes(),StandardCharsets.UTF_8));assertTrue(data.toString().contains("الدراجة"));assertTrue(DialogueStore.get(context).snapshot().toString().contains(selected.text));
 });}
 @Test public void personalMemoryAutomaticallyPersistsAndDoesNotOverwriteOrImportTwice()throws Exception{
  java.io.File disk=java.io.File.createTempFile("dex-private-memory",".json",context.getCacheDir());
  DialogueStore first=new DialogueStore(disk);
  try{
   first.rememberArea("GTA6","We should leave.","علينا المغادرة.");
   var keep=new JSONObject().put("Game","GTA6").put("English","We should leave.").put("Arabic","ينبغي أن نغادر.");
   var add=new JSONObject().put("Game","GTA6").put("English","Open the door.").put("Arabic","افتح الباب.");
   byte[] seed=(keep+"\n"+add+"\n").getBytes(StandardCharsets.UTF_8);
   AiPreferences.prefs(context).edit().putBoolean("preferSaved",false).putBoolean("reviewedOnly",true).commit();
   context.getSharedPreferences("reading",0).edit().putBoolean("history",false).commit();
   first.loadPrivateMemory(context,new java.io.ByteArrayInputStream(seed));
   assertTrue(context.getSharedPreferences("reading",0).getBoolean("history",false));
   assertTrue(AiPreferences.preferSaved(context));
   assertFalse(AiPreferences.memoryOnly(context));
   first.flush();
   assertFalse(AiPreferences.prefs(context).getString("privateMemoryHash","").isEmpty());
   DialogueStore reopened=new DialogueStore(disk);
   assertEquals("علينا المغادرة.",reopened.remembered("GTA6","We should leave."));
   assertEquals("افتح الباب.",reopened.remembered("GTA6","Open the door."));
   reopened.clear();
   reopened.flush();
   reopened.loadPrivateMemory(context,new java.io.ByteArrayInputStream(seed));
   assertNull(reopened.remembered("GTA6","Open the door."));
  }finally{disk.delete();}
 }
 @Test public void importedDialoguePrefersDeviceMemoryAndAnUnknownLineFallsBackToDeepL()throws Exception{withProvider(200,(service,calls,relay)->{
  String saved="We'll meet by the station.";
  var row=new JSONObject().put("Game","GTA6").put("English",saved).put("Arabic","سنلتقي قرب المحطة.");
  try(var input=new java.io.BufferedReader(new java.io.StringReader(row.toString()))){
   assertEquals(1,DialogueStore.get(context).importComparisonHistory(input));
  }
  float[] roi=ReadingCards.primary(context);
  var first=select(List.of(line(saved,110,70,700,90)),800,110,roi,false);
  service.processRecognized(saved,first,800,110,roi,SystemClock.elapsedRealtime(),0);
  assertEquals("سنلتقي قرب المحطة.",Status.arabic);
  assertEquals(0,calls.get());
  String fresh="The purple bicycle is behind the station.";
  var second=select(List.of(line(fresh,110,70,700,90)),800,110,roi,false);
  org.robolectric.shadows.ShadowSystemClock.advanceBy(java.time.Duration.ofMillis(30));
  service.processRecognized(fresh,second,800,110,roi,SystemClock.elapsedRealtime(),0);
  await(()->Status.arabic.contains("الدراجة"));
  assertEquals(1,calls.get());
  DialogueStore.get(context).flush();
  assertNotNull(DialogueStore.get(context).remembered("GTA6",fresh));
 });}
 @Test public void knownLinesPublishTogetherWithoutNetworkAndArchiveWithoutManualExport()throws Exception{withProvider(200,(service,calls,relay)->{
  context.getSharedPreferences("reading",0).edit().putBoolean("archiveDialogueSessions",true).commit();
  var store=DialogueStore.get(context);
  String first="Jason: Stay near the wagon.",second="Lucia: I'll keep the light on.";
  store.rememberArea("GTA6",first,"جيسون: ابق قرب العربة.");
  store.rememberArea("GTA6",second,"لوسيا: سأترك الضوء مشتعلاً.");
  float[] roi=ReadingCards.primary(context);
  String pair=first+"\n"+second;
  var selected=new DialogueRegion.Selection(pair,"selected",2,2,null,true);
  service.processRecognized(pair,selected,800,110,roi,SystemClock.elapsedRealtime(),0);
  assertTrue(Status.arabic.contains("العربة"));assertTrue(Status.arabic.contains("الضوء"));
  assertEquals(0,calls.get());
  store.flush();
  assertEquals(1,store.sessionArchives().length);
  var out=new java.io.ByteArrayOutputStream();store.copySessionArchive(store.sessionArchives()[0].getName(),out);
  var archived=new JSONObject(out.toString(StandardCharsets.UTF_8).strip());
  assertEquals(pair,archived.getString("source"));
  assertEquals(0,archived.getLong("translation_ms"));
  assertFalse(archived.has("key"));
  ReflectionHelpers.setField(service,"directActive",true);
  CaptureService.pauseDirect(true);
  store.flush();
  service.processRecognized(first,new DialogueRegion.Selection(first,"selected",1,1,null,true),800,110,roi,SystemClock.elapsedRealtime(),1);
  assertTrue(Status.arabic.contains("العربة"));
  assertEquals(0,calls.get());
  store.flush();
  assertEquals(2,store.sessionArchives().length);
 });}
 @Test public void sameUnlabelledLineWithDifferentPunctuationKeepsItsFirstDeepLTranslation()throws Exception{withProvider(200,(service,calls,relay)->{
  float[] roi=ReadingCards.primary(context);
  String full="We can still meet at the old station.";
  var first=select(List.of(line(full,110,70,700,90)),800,110,roi,false);
  service.processRecognized(full,first,800,110,roi,SystemClock.elapsedRealtime(),0);
  await(()->!Status.arabic.isEmpty());
  String original=Status.arabic;
  String variant="We can stiil meet at the old station!";
  var repeated=select(List.of(line(variant,110,70,700,90)),800,110,roi,false);
  service.processRecognized(variant,repeated,800,110,roi,SystemClock.elapsedRealtime(),0);
  assertEquals(full,Status.source);
  assertEquals(original,Status.arabic);
  assertEquals(1,calls.get());
 });}
 @Test public void savedLineKeepsPendingWorkAndRejectsAnOlderPresentation()throws Exception{
  var controller=Robolectric.buildService(CaptureService.class).create();
  try{
   CaptureService service=controller.get();
   DialogueWorkQueue queue=ReflectionHelpers.getField(service,"localQueue");
   queue.offer("Jason: Take the old road.",0,10,10);
   Method ready=CaptureService.class.getDeclaredMethod("publishReady",String.class,String.class,long.class,long.class,int.class,String.class);
   ready.setAccessible(true);
   ready.invoke(service,"Lucia: Follow this road.","لوسيا: اتبع هذا الطريق.",30L,40L,0,"ذاكرة الجهاز");
   assertTrue(Status.arabic.contains("اتبع هذا الطريق"));
   assertEquals("Jason: Take the old road.",queue.take().source);
   ready.invoke(service,"Jason: Take the old road.","جيسون: اسلك الطريق القديم.",10L,20L,0,"ذاكرة الجهاز");
   assertTrue(Status.arabic.contains("اتبع هذا الطريق"));
  }finally{controller.destroy();}
 }
 @Test public void staleReservedDialogueDoesNotReachTheProviderBeforeAFreshLine()throws Exception{withProvider(200,(service,calls,relay)->{
  ExecutorService worker=ReflectionHelpers.getField(service,"aiWorker");
  CountDownLatch started=new CountDownLatch(1),release=new CountDownLatch(1);
  worker.execute(()->{started.countDown();try{release.await();}catch(InterruptedException interrupted){Thread.currentThread().interrupt();}});
  try{
   assertTrue(started.await(2,TimeUnit.SECONDS));
   float[] roi=ReadingCards.primary(context);
   var old=new DialogueRegion.Selection("Lucia: Turn left behind the purple garage.","selected",1,1,null,true);
   service.processRecognized(old.text,old,800,110,roi,SystemClock.elapsedRealtime(),0);
   DialogueWorkQueue queue=ReflectionHelpers.getField(service,"localQueue");
   assertTrue(queue.working());
   org.robolectric.shadows.ShadowSystemClock.advanceBy(java.time.Duration.ofMillis(2550));
   var fresh=new DialogueRegion.Selection("Lucia: The purple bicycle is behind the station.","selected",1,1,null,true);
   service.processRecognized(fresh.text,fresh,800,110,roi,SystemClock.elapsedRealtime(),0);
   release.countDown();
   await(()->!Status.arabic.isEmpty());
   assertEquals(1,calls.get());
   assertEquals(fresh.text,Status.source);
   assertTrue(PipelineLog.snapshot(context).toString().contains("expired_before_inference"));
  }finally{release.countDown();}
 });}
 @Test public void providerFailureAndRetryWaitAreVisibleWithoutLeakingKeysOrRepeatingRequests()throws Exception{withProvider(429,(service,calls,relay)->{
  float[] roi=ReadingCards.primary(context);var selected=new DialogueRegion.Selection("Lucia: The purple bicycle is behind the station.","selected",1,1,null,true);service.processRecognized(selected.text,selected,800,110,roi,SystemClock.elapsedRealtime(),0);await(()->PipelineLog.snapshot(context).toString().contains("request_failed"));await(()->ReflectionHelpers.<Long>getField(service,"cloudRetryAfter")>0);String log=PipelineLog.snapshot(context).toString();assertTrue(log.contains("429"));assertFalse(log.contains("dummy-provider-key"));service.processRecognized(selected.text,selected,800,110,roi,SystemClock.elapsedRealtime(),0);assertEquals(1,calls.get());assertTrue(PipelineLog.snapshot(context).toString().contains("retry_wait"));assertTrue(Status.arabic.isEmpty());
 });}
 @Test public void identicalPhoneWordingCannotVetoASubtitleFromADifferentRegion()throws Exception{
  ReadingCards.save(context,new JSONArray().put(ReadingCards.card("phone","جوال","phone",ReadingCards.box(.3,.1,.75,.7),ReadingCards.box(.1,.1,.4,.9),true)));try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("سألقاك."),v->{},null)){
   DetectionParity070Test.accept(areas,DetectionParity070Test.chat(.1f));org.robolectric.shadows.ShadowSystemClock.advanceBy(java.time.Duration.ofMillis(150));DetectionParity070Test.accept(areas,DetectionParity070Test.chat(.1f));assertTrue(areas.ownsSource("I will come meet you."));
   withProvider(200,(service,calls,relay)->{ReflectionHelpers.setField(service,"areas",areas);float[] roi=ReadingCards.primary(context);var selection=new DialogueRegion.Selection("I will come meet you.","selected",1,1,null,false);service.processRecognized(selection.text,selection,800,110,roi,SystemClock.elapsedRealtime(),0);await(()->!Status.arabic.isEmpty());assertEquals(1,calls.get());});
  }
 }
 @Test public void exportedLogIncludesRejectedFramesAndErrorsAsWellAsSuccessfulTranslations()throws Exception{PipelineLog.event("bike-phone","request_failed","فشل الطلب","A phone message.","",new JSONObject().put("error_code","http_429").put("http_status",429));DialogueStore.get(context).add("GTA6","subtitles","Good morning.","صباح الخير.","DeepL");try(var activity=Robolectric.buildActivity(HistoryActivity.class).setup()){Button button=find(activity.get().getWindow().getDecorView(),"تصدير سجل المقارنة مع الأوقات");assertNotNull(button);button.performClick();String exported=ReflectionHelpers.getField(activity.get(),"pendingExport");assertTrue(exported.contains("http_429"));assertTrue(exported.contains("Good morning."));assertTrue(exported.contains("effective_dialogue_region"));assertFalse(exported.contains("dummy-provider-key"));}}
 static Button find(View view,String label){if(view instanceof Button&&((Button)view).getText().toString().equals(label))return(Button)view;if(view instanceof ViewGroup)for(int i=0;i<((ViewGroup)view).getChildCount();i++){Button found=find(((ViewGroup)view).getChildAt(i),label);if(found!=null)return found;}return null;}
 interface Action{void run(CaptureService service,AtomicInteger calls,RelayServer relay)throws Exception;}
 void withProvider(int status,Action action)throws Exception{
  AtomicInteger calls=new AtomicInteger();NanoHTTPD endpoint=new NanoHTTPD("127.0.0.1",0){public Response serve(IHTTPSession session){calls.incrementAndGet();return newFixedLengthResponse(status==200?Response.Status.OK:Response.Status.TOO_MANY_REQUESTS,"application/json",status==200?"{\"translations\":[{\"text\":\"لوسيا: الدراجة البنفسجية خلف المحطة.\"}]}":"{}");}};endpoint.start();
  var controller=Robolectric.buildService(CaptureService.class).create();CaptureService service=controller.get();CaptureService.current=service;var config=new AiPreferences.Config("deepl","auto","Grand Theft Auto VI","dummy-provider-key",true);
  ReflectionHelpers.setField(service,"engine",config);ReflectionHelpers.setField(service,"ready",true);ReflectionHelpers.setField(service,"dialogueTransport",(CaptureService.DialogueTransport)(cfg,source,previous)->AiClient.send(cfg,source,previous,"http://127.0.0.1:"+endpoint.getListeningPort()+"/translate"));
  Constructor<RelayServer> constructor=RelayServer.class.getDeclaredConstructor(String.class,int.class,long.class,Context.class);constructor.setAccessible(true);RelayServer relay=constructor.newInstance("12345678",0,2500L,context);relay.start();ReflectionHelpers.setField(service,"server",relay);
  try{action.run(service,calls,relay);}finally{controller.destroy();endpoint.stop();relay.stop();}
 }
 static void await(java.util.function.BooleanSupplier ready)throws Exception{long end=System.nanoTime()+4_000_000_000L;while(!ready.getAsBoolean()&&System.nanoTime()<end){Shadows.shadowOf(Looper.getMainLooper()).idle();Thread.sleep(10);}Shadows.shadowOf(Looper.getMainLooper()).idle();assertTrue("Pipeline did not complete within four seconds",ready.getAsBoolean());}
}
