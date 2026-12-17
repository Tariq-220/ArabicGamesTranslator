package dev.arabicgames.phone;
import static org.junit.Assert.*;
import android.app.Activity;import android.content.*;import android.graphics.RectF;
import org.json.*;import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;import org.robolectric.annotation.Config;
import java.util.*;import java.util.concurrent.*;import java.lang.reflect.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35)
public class DetectionParity070Test {
 @Before public void reset(){Context c=RuntimeEnvironment.getApplication();c.getSharedPreferences("reading",0).edit().clear().commit();c.getSharedPreferences("area-memory",0).edit().clear().commit();}
 @Test public void RecordedLabelsAndMultiturnAuthorsMatchWindowsRules(){
  assertEquals("Jason: Come here.\nLucia: Wait!",CaptionPolicy.canonical("Di Jason: Come here.\nJJ Lucia: Wait!"));
  assertEquals("جيسون: لا.\nلوسيا: لماذا؟",CaptionPolicy.localize("Jason: No.\nLucia: Why?","Lucia: لا.\nJason: لماذا؟"));
  assertEquals("رجل الفلامنغو: لماذا؟",CaptionPolicy.localize("Flamingo Man: Why?","Flamingo الرجل: لماذا؟"));
  assertEquals("Dr Jason: Stay here.",CaptionPolicy.canonical("Dr Jason: Stay here."));
  assertEquals("Jason: Okay. Shit.",DialogueProfile.english("Jason: OkaL Shit","GTA6"));
  assertEquals("Back at the crib.",MessageText.clean("Back at the crib. •V •e e'"));
 }
 @Test public void DamagedContinuousLabelCannotRequestTheSameSlowDialogueAgain(){
  DialogueContinuity c=new DialogueContinuity();String s="Raul: We've put in the work, now it is time to get paid.";c.filter(s,0,1);
  assertEquals(s,c.filter("Ikaul: We've put in the work, now it is time to get paid.",1500,1));
  assertEquals(s,c.filter("Ikaul: We've put in the work, now it is time to get paid.",3000,1));
  String reply="Lucia: We've put in the work, now it is time to get paid.";assertEquals(reply,c.filter(reply,3100,1));
  String changed="Lucia: Do not bring 3 cars?";assertEquals(changed,c.filter(changed,3200,1));
  assertEquals("Ikaul: A new sentence.",c.filter("Ikaul: A new sentence.",3300,2));
 }
 @Test public void briefEmptyFrameAndMinorOcrNoiseKeepOneDialogueWording(){
  DialogueContinuity c=new DialogueContinuity();
  String first="Lucia: We can still leave from here.";
  assertEquals(first,c.filter(first,1000,1));
  assertEquals("",c.filter("",1120,1));
  assertEquals(first,c.filter("Lucia: We can stiil leave from here.",1230,1));
  assertEquals(first,c.filter("Lucia: We can still leave from",1330,1));
  assertEquals("Lucia: We can still leave.",c.filter("Lucia: We can still leave.",1370,1));
  String newSpeaker="Jason: We can still leave from here.";
  assertEquals(newSpeaker,c.filter(newSpeaker,1400,1));
 }
 @Test public void DimPhoneAtEitherHandPositionUsesSeparatedMessages(){
  for(float left:new float[]{.08f,.48f}){List<PhoneAreas.Row> rows=chat(left);assertTrue(PhoneMessageEvidence.coherent(rows,500,700));}
  List<PhoneAreas.Row> paragraph=Arrays.asList(row("Jason",.1f,.1f,.4f),row("This paragraph wraps onto the",.1f,.3f,.7f),row("following line and then the",.1f,.37f,.7f),row("last line of the same paragraph.",.1f,.44f,.7f));
  assertFalse(PhoneMessageEvidence.coherent(paragraph,500,700));
 }
 @Test public void PartialPhoneReadKeepsOtherMessagesForABoundedTime()throws Exception{
  Context c=RuntimeEnvironment.getApplication();c.getSharedPreferences("reading",0).edit().clear().commit();JSONObject phone=ReadingCards.card("phone","الجوال","phone",ReadingCards.box(.3,.1,.75,.95),ReadingCards.box(.05,.1,.4,.95),true);ReadingCards.save(c,new JSONArray().put(phone));
  List<JSONObject> output=new ArrayList<>();PhoneAreas areas=new PhoneAreas(c,s->CompletableFuture.completedFuture("ترجمة عربية واضحة."),output::add,null);
  List<PhoneAreas.Row> rows=chat(.1f);accept(areas,rows);advance(200);accept(areas,chat(.1f));assertFalse(output.isEmpty());assertTrue(areas.ownsSource("I will come meet you."));assertFalse(areas.ownsSource("Jason: I will come meet you."));
  advance(1500);accept(areas,new ArrayList<>(chat(.1f).subList(1,3)));JSONObject shown=output.get(output.size()-1);assertEquals(4,shown.getJSONObject("panel").getJSONArray("cells").length());
  for(int i=0;i<5;i++){advance(1000);accept(areas,new ArrayList<>(chat(.1f).subList(1,3)));}assertEquals(3,output.get(output.size()-1).getJSONObject("panel").getJSONArray("cells").length());areas.close();
 }
 @Test public void matchingPixelsCannotKeepAMenuAfterRepeatedNegativeReads()throws Exception{
  Context c=RuntimeEnvironment.getApplication();
  var box=ReadingCards.box(0,0,1,1);
  ReadingCards.save(c,new JSONArray().put(ReadingCards.card("menu","القائمة","menu",box,box,true)));
  List<JSONObject> output=new ArrayList<>();
  try(PhoneAreas areas=new PhoneAreas(c,s->CompletableFuture.completedFuture("ترجمة"),output::add,null)){
   Object state=org.robolectric.util.ReflectionHelpers.<List<?>>getField(areas,"states").get(0);
   var frame=android.graphics.Bitmap.createBitmap(120,50,android.graphics.Bitmap.Config.ARGB_8888);
   frame.eraseColor(android.graphics.Color.BLACK);
   for(int x=60;x<120;x++)for(int y=0;y<50;y++)frame.setPixel(x,y,android.graphics.Color.WHITE);
   var screen=new RectF(0,0,1,1);
   var witness=CaptionWitness.from(frame,screen,screen);
   assertNotNull(witness);
   var rows=new ArrayList<>(List.of(row("Progress",.1f,.2f,.5f)));
   org.robolectric.util.ReflectionHelpers.setField(state,"rows",rows);
   org.robolectric.util.ReflectionHelpers.setField(state,"witnesses",List.of(witness));
   org.robolectric.util.ReflectionHelpers.setField(state,"visible",true);
   advance(200);
   areas.verifyFrame(frame);
   accept(areas,List.of());
   assertTrue(output.isEmpty());
   advance(180);
   areas.verifyFrame(frame);
   accept(areas,List.of());
   Shadows.shadowOf(android.os.Looper.getMainLooper()).idleFor(java.time.Duration.ofMillis(275));
   assertTrue(output.stream().anyMatch(v->v.optBoolean("clear")));
   frame.recycle();
  }
 }
 @Test public void ManualObjectiveTopIsNotMovedBackAboveItsReadingBox()throws Exception{
  JSONObject card=ReadingCards.card("mission","المهمة","instructions",ReadingCards.box(.1,.8,.9,.9),ReadingCards.box(.2,.94,.8,.99),true).put("fontSize",28);
  assertEquals(.94,CaptionPolicy.objective(card,"Go there","اذهب إلى هناك").getJSONObject("output").getDouble("top"),.0001);
 }
 @Test public void NestedSettingsStayFloatingAndTheSameXboxSessionResumes()throws Exception{
  try(var xbox=Robolectric.buildActivity(XboxActivity.class).setup();var settings=Robolectric.buildActivity(AiSettingsActivity.class,new Intent().putExtra(LiveTools.PANEL,true)).setup()){
   XboxActivity player=xbox.get();Field tools=XboxActivity.class.getDeclaredField("toolsOpen");tools.setAccessible(true);tools.setBoolean(player,true);
   Field reader=XboxActivity.class.getDeclaredField("reading");reader.setAccessible(true);dev.arabicgames.ReadingSession reading=(dev.arabicgames.ReadingSession)reader.get(player);reading.start();
   Field browser=XboxActivity.class.getDeclaredField("browser");browser.setAccessible(true);Object original=browser.get(player);
   xbox.pause();assertTrue(reading.active());LiveTools.background();assertFalse(reading.active());LiveTools.foreground(settings.get());assertTrue(reading.active());assertSame(original,browser.get(player));
   LiveTools.navigate(settings.get(),TimingActivity.class);Intent next=Shadows.shadowOf(settings.get()).getNextStartedActivityForResult().intent;assertTrue(next.getBooleanExtra(LiveTools.PANEL,false));assertEquals(TimingActivity.class.getName(),next.getComponent().getClassName());
  }
 }
 @Test public void CloudPhoneUsesOneBoundedTransportBatchAndReusesDurableAreaMemory()throws Exception{
  Context c=RuntimeEnvironment.getApplication();JSONObject phone=ReadingCards.card("phone","الجوال","phone",ReadingCards.box(.3,.1,.75,.95),ReadingCards.box(.05,.1,.4,.95),true);ReadingCards.save(c,new JSONArray().put(phone));
  java.util.concurrent.atomic.AtomicInteger calls=new java.util.concurrent.atomic.AtomicInteger();List<JSONObject> out=new ArrayList<>();PhoneAreas areas=new PhoneAreas(c,s->{throw new AssertionError("Expected batch");},out::add,null);
  areas.batch(texts->{calls.incrementAndGet();assertEquals(3,texts.size());return CompletableFuture.completedFuture(Arrays.asList("انتظر.","أوشكت على الوصول!","سآتي لمقابلتك."));},()->true);
  accept(areas,chat(.1f));advance(200);accept(areas,chat(.1f));assertEquals(1,calls.get());areas.close();
  List<JSONObject> next=new ArrayList<>();PhoneAreas reopened=new PhoneAreas(c,s->{throw new AssertionError("Expected saved memory");},next::add,null);accept(reopened,chat(.1f));advance(200);accept(reopened,chat(.1f));assertTrue(next.stream().anyMatch(v->!v.optBoolean("clear")));reopened.close();
 }
 static List<PhoneAreas.Row> chat(float left){return new ArrayList<>(Arrays.asList(row("Jason",left+.1f,.12f,left+.2f),row("Hang on",left,.32f,left+.28f),row("Almost there!",left+.02f,.55f,left+.32f),row("I will come meet you.",left,.80f,left+.36f)));}
 static PhoneAreas.Row row(String s,float left,float top,float right){return new PhoneAreas.Row(s,new RectF(left,top,right,top+.06f),"#282828","#FFFFFF",false);}
 static void advance(int ms){org.robolectric.shadows.ShadowSystemClock.advanceBy(java.time.Duration.ofMillis(ms));}
 static void accept(PhoneAreas areas,List<PhoneAreas.Row> rows)throws Exception{Field f=PhoneAreas.class.getDeclaredField("states");f.setAccessible(true);Object state=((List<?>)f.get(areas)).get(0);Field g=state.getClass().getDeclaredField("generation");g.setAccessible(true);Method m=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class);m.setAccessible(true);m.invoke(areas,state,g.getLong(state),rows);}
}
