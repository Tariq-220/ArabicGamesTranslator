// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.*;import android.graphics.*;import android.os.*;import android.view.*;import android.widget.*;import org.json.*;import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;import org.robolectric.annotation.*;import org.robolectric.util.ReflectionHelpers;
import java.lang.reflect.*;import java.time.Duration;import java.util.*;import java.util.concurrent.*;import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35)
public class PhoneStability089Test {
 Context context;
 @Before public void reset(){context=RuntimeEnvironment.getApplication();context.getSharedPreferences("reading",0).edit().clear().commit();context.getSharedPreferences("area-memory",0).edit().clear().commit();AiPreferences.clearSession();Status.areaCaptions.clear();PhoneVideoPreview.latest=null;ReadingCardsActivity.previewActive=false;}
 @After public void release(){PhoneVideoPreview.latest=null;ReadingCardsActivity.previewActive=false;}
 @Test public void rendererFailureKeepsTheActivityAndAllowsReconnection(){
  try(var controller=Robolectric.buildActivity(XboxActivity.class).setup()){
   XboxActivity activity=controller.get();
   XboxWebView initial=ReflectionHelpers.getField(activity,"browser");
   assertNotNull(initial);
   controller.pause();
   ReflectionHelpers.callInstanceMethod(activity,"rendererStopped",
       ReflectionHelpers.ClassParameter.from(boolean.class,true));
   assertNull(ReflectionHelpers.getField(activity,"browser"));
   assertFalse(activity.isFinishing());
   Button retry=ReflectionHelpers.getField(activity,"retryXbox");
   assertEquals(View.VISIBLE,retry.getVisibility());
   retry.performClick();
   XboxWebView restored=ReflectionHelpers.getField(activity,"browser");
   assertNotNull(restored);
   assertNotSame(initial,restored);
  }
 }
 @Test public void editingAlwaysCapturesAWholePictureEvenBetweenAuxiliaryReads(){assertFalse(XboxActivity.fullFrameForCapture());ReadingCardsActivity.previewActive=true;assertTrue(XboxActivity.fullFrameForCapture());ReadingCardsActivity.previewActive=false;assertFalse(XboxActivity.fullFrameForCapture());}
 @Test public void editorRespectsAnExactPlayerHeightInsteadOfResizingIt()throws Exception{CardPreview editor=new CardPreview(context,ReadingCards.dialogue(context),Ui.ACCENT,()->{});editor.measure(View.MeasureSpec.makeMeasureSpec(720,View.MeasureSpec.EXACTLY),View.MeasureSpec.makeMeasureSpec(300,View.MeasureSpec.EXACTLY));assertEquals(300,editor.getMeasuredHeight());editor.measure(View.MeasureSpec.makeMeasureSpec(720,View.MeasureSpec.EXACTLY),View.MeasureSpec.makeMeasureSpec(0,View.MeasureSpec.UNSPECIFIED));assertEquals(405,editor.getMeasuredHeight());}
 @Test @Config(qualifiers="w412dp-h892dp-port") public void dedicatedEditorPersistsTheActualCrop()throws Exception{
  try(var xbox=Robolectric.buildActivity(XboxActivity.class).setup()){
   PhoneRepair086Test.layout(xbox.get().getWindow().getDecorView(),412,892);LiveTools.open(xbox.get(),ReadingCardsActivity.class);xbox.pause();
   try(var tools=Robolectric.buildActivity(ReadingCardsActivity.class,new Intent().putExtra(LiveTools.PANEL,true)).setup()){
    View content=tools.get().findViewById(android.R.id.content);
    assertEquals(1,PhoneRepair086Test.count(content,CardPreview.class));
    CardPreview editor=content.findViewWithTag("selected-card-overlay");assertNotNull(editor);PhoneRepair086Test.layout(editor,720,405);Bitmap frame=Bitmap.createBitmap(720,405,Bitmap.Config.ARGB_8888);editor.draw(new Canvas(frame));float[] original=ReadingCards.primary(context);float x=(original[0]+original[2]/2)*720,y=(original[1]+original[3]/2)*405;
    touch(editor,MotionEvent.ACTION_DOWN,x,y);touch(editor,MotionEvent.ACTION_MOVE,x+18,y-20);touch(editor,MotionEvent.ACTION_UP,x+18,y-20);float[] saved=ReadingCards.primary(context);assertEquals(original[0]+.025f,saved[0],.001f);assertEquals(original[1]-20f/405,saved[1],.001f);frame.recycle();
   }
  }
 }
 static void touch(View view,int action,float x,float y){MotionEvent e=MotionEvent.obtain(1,2,action,x,y,0);assertTrue(view.dispatchTouchEvent(e));e.recycle();}
 JSONObject phone(String id,double left,double right)throws Exception{return ReadingCards.card(id,id,"phone",ReadingCards.box(left,.1,right,.95),ReadingCards.box(.05,.1,.4,.95),true).put("phoneGoneMs",200).put("durationMs",1200);}
 @Test public void overlappingHandCarAndBikeCropsKeepOneConfirmedOwner()throws Exception{
  ReadingCards.save(context,new JSONArray().put(phone("phone",.3,.75)).put(phone("car-phone",.5,.85)).put(phone("bike-phone",.2,.5)));List<JSONObject> events=new ArrayList<>();try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("ترجمة عربية واضحة."),events::add,null)){
   accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));assertEquals(Set.of("phone"),visible(events));
   for(int pass=0;pass<3;pass++){for(int i=1;i<3;i++){List<PhoneAreas.Row> rows=chat();rows.add(DetectionParity070Test.row("An extra longer visible phone message.",.1f,.92f,.5f));accept(areas,i,rows);}accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));assertEquals(Set.of("phone"),visible(events));}
  }
 }
 @Test public void importedCarVariantCanReadWithoutAnotherPhoneCardOwningItsCrop()throws Exception{
  JSONObject car=phone("imported-car-token",.50,.88).put("variant","car");
  ReadingCards.save(context,new JSONArray().put(phone("phone",.25,.78)).put(car));
  List<JSONObject> events=new ArrayList<>();
  try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("ترجمة عربية واضحة."),events::add,null)){
   accept(areas,1,chat());
   Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));
   assertEquals(Set.of("phone"),visible(events));
   assertEquals(car.getString("id"),events.get(events.size()-1).optString("sourceCard"));
  }
  assertTrue(ReadingCards.matchesPhoneScene(car,"car-phone"));
  assertFalse(ReadingCards.matchesPhoneScene(car,"bike-phone"));
 }
 @Test public void absenceTimerUsesTheCardSettingAndLateTranslationCannotResurrectBubbles()throws Exception{
  ReadingCards.save(context,new JSONArray().put(phone("phone",.3,.75)));List<JSONObject> events=new ArrayList<>();CompletableFuture<String> remote=new CompletableFuture<>();try(PhoneAreas areas=new PhoneAreas(context,s->remote,events::add,null)){
   accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));accept(areas,0,new ArrayList<>());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(100));remote.complete("ترجمة وصلت بعد إغلاق جوال اللعبة.");assertTrue(events.isEmpty());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(210));assertFalse(areas.ownsSource("I will come meet you."));assertTrue(visible(events).isEmpty());
  }
 }
 @Test public void positiveReadCancelsAbsenceAndActualCloseClearsBeforeDisplayDuration()throws Exception{
  ReadingCards.save(context,new JSONArray().put(phone("phone",.3,.75)));List<JSONObject> events=new ArrayList<>();try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("ترجمة عربية واضحة."),events::add,null)){
   accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));assertEquals(Set.of("phone"),visible(events));accept(areas,0,new ArrayList<>());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(100));accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(110));assertEquals(Set.of("phone"),visible(events));accept(areas,0,new ArrayList<>());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(210));assertEquals(Set.of("phone"),visible(events));accept(areas,0,new ArrayList<>());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(110));assertTrue(visible(events).isEmpty());assertTrue(events.get(events.size()-1).getBoolean("clear"));
  }
 }
 @Test public void aClearedOwnerHandsOverToTheOtherPhoneCrop()throws Exception{
  ReadingCards.save(context,new JSONArray().put(phone("phone",.3,.75)).put(phone("car-phone",.76,.98)));List<JSONObject> events=new ArrayList<>();try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("ترجمة عربية واضحة."),events::add,null)){
   accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));accept(areas,0,new ArrayList<>());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(210));accept(areas,0,new ArrayList<>());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(110));accept(areas,1,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));assertEquals(Set.of("phone"),visible(events));assertEquals("car-phone",events.get(events.size()-1).optString("sourceCard"));
  }
 }
 @Test public void independentSecondReadingAtAnotherPlaceIsNotGloballySuppressed()throws Exception{
  ReadingCards.save(context,new JSONArray().put(phone("one",.05,.35).put("independent",true)).put(phone("two",.65,.95).put("independent",true)));List<JSONObject> events=new ArrayList<>();try(PhoneAreas areas=new PhoneAreas(context,s->CompletableFuture.completedFuture("ترجمة عربية واضحة."),events::add,null)){accept(areas,0,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));accept(areas,1,chat());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));assertEquals(Set.of("one","two"),visible(events));}
 }
 @Test public void inboxPreviewsDoNotBlockAnOpenThreadWithAnAttachment()throws Exception{
  ReadingCards.save(context,new JSONArray().put(phone("phone",.30,.75)));
  List<JSONObject> events=new ArrayList<>();
  List<String> requested=new ArrayList<>();
  try(PhoneAreas areas=new PhoneAreas(context,text->{
   requested.add(text);
   return CompletableFuture.completedFuture("ترجمة عربية واضحة.");
  },events::add,null)){
   accept(areas,0,List.of(
       lightPhoneRow("Suggested",.10f,.04f,.60f),
       lightPhoneRow("Jason",.10f,.12f,.45f),
       lightPhoneRow("Almost there!",.1f,.20f,.75f),
       lightPhoneRow("Messages",.10f,.31f,.60f),
       lightPhoneRow("Tyler",.1f,.40f,.42f)));
   Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));
   assertTrue(requested.isEmpty());
   accept(areas,0,List.of(
       lightPhoneRow("Tyler",.32f,.07f,.49f),
       lightPhoneRow("Hey, how are you doing?",.18f,.20f,.64f),
       lightPhoneRow("I wanted to tell you what happened.",.18f,.23f,.66f),
       lightPhoneRow("Meetup reminder",.22f,.62f,.61f)));
   Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(150));
   assertTrue(requested.stream().anyMatch(text->text.contains("how are you doing")));
   assertTrue(requested.contains("Meetup reminder"));
   assertEquals(Set.of("phone"),visible(events));
   accept(areas,0,List.of());
   Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(310));
   assertTrue(visible(events).isEmpty());
  }
 }
 private static PhoneAreas.Row lightPhoneRow(String source,float left,float top,float right){
  return new PhoneAreas.Row(source,new RectF(left,top,right,top+.028f),"#DDE4EE","#20232A",false);
 }
 @Test public void completeUnlabelledReplyAvoidsAnotherFrameButPartialAndMultilineStillSettle()throws Exception{assertEquals(0,DialogueRegion.settle("Sure, fine.",120));assertEquals(0,DialogueRegion.settle("Workers: It's whatever!",120));assertEquals(120,DialogueRegion.settle("I will go to",120));assertEquals(120,DialogueRegion.settle("A partial\nSecond line.",120));assertTrue(PhoneAreas.dialogue("Workers: Sure, fine."));JSONObject body=AiRequest.body(new AiPreferences.Config("deepl","auto","GTA6","key",true,true),"Sure, fine.",List.of("older → قديم","latest → آخر"));assertTrue(body.getString("context").length()<220);assertTrue(body.getString("context").contains("latest"));assertFalse(body.getString("context").contains("older"));assertFalse(body.has("model_type"));assertEquals("Sure, fine.",body.getJSONArray("text").getString(0));}
 static List<PhoneAreas.Row> chat(){return DetectionParity070Test.chat(.1f);}
 static Set<String> visible(List<JSONObject> events){Set<String> out=new HashSet<>();for(JSONObject event:events){if(event.optBoolean("clear"))out.remove(event.optString("id"));else out.add(event.optString("id"));}return out;}
 static void accept(PhoneAreas areas,int index,List<PhoneAreas.Row> rows)throws Exception{List<?> states=ReflectionHelpers.getField(areas,"states");Object state=states.get(index);long generation=ReflectionHelpers.getField(state,"generation");Method accept=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class);accept.setAccessible(true);accept.invoke(areas,state,generation,rows);}
}
