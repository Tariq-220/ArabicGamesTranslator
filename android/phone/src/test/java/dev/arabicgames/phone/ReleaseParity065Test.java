package dev.arabicgames.phone;
import static org.junit.Assert.*;
import android.content.*;import android.graphics.RectF;import org.json.*;
import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;
import java.util.*;import java.util.concurrent.*;import java.lang.reflect.*;
@RunWith(RobolectricTestRunner.class)
public class ReleaseParity065Test {
 private Context c;
 @Before public void reset(){c=RuntimeEnvironment.getApplication();c.getSharedPreferences("reading",0).edit().clear().commit();c.getSharedPreferences("area-memory",0).edit().clear().commit();}
 @Test public void UpgradeSnapshotsTheCurrentCardsOnceWithoutMovingThem()throws Exception{
  JSONArray old=ReadingCards.defaults(c);old.getJSONObject(1).put("fontSize",36).put("source",ReadingCards.box(.2,.3,.6,.9));String raw=old.toString();
  c.getSharedPreferences("reading",0).edit().putString(ReadingCards.KEY,raw).putString(ReadingCards.BASE,"[]").commit();
  assertEquals(raw,ReadingCards.load(c).toString());assertEquals(36,ReadingCards.restore(c,"phone").getInt("fontSize"));
  old.getJSONObject(1).put("fontSize",22);ReadingCards.save(c,old);ReadingCards.load(c);assertEquals(36,ReadingCards.restore(c,"phone").getInt("fontSize"));
 }
 @Test public void BikeIsASeparateDisabledTemplateAndOutputResizePreservesSource()throws Exception{
  JSONArray cards=ReadingCards.defaults(c);JSONObject bike=null;for(int i=0;i<cards.length();i++)if(cards.getJSONObject(i).getString("id").equals("bike-phone"))bike=cards.getJSONObject(i);
  assertNotNull(bike);assertFalse(bike.getBoolean("enabled"));String source=bike.getJSONObject("source").toString();float width=ReadingCards.bounds(bike,"output")[2];ReadingCards.resizeOutput(bike,1.2);assertEquals(source,bike.getJSONObject("source").toString());assertTrue(ReadingCards.bounds(bike,"output")[2]>width);
 }
 @Test public void MiaPrefixesAndMetadataDoNotCreateDifferentDialogues(){
  String original="Mia: Baby, your mama is a genius.";assertEquals(original,CaptionPolicy.canonical("• Mia: Baby, your mama is a genius."));assertEquals(original,CaptionPolicy.canonical("o. Mia: Baby, your mama is a genius."));assertEquals(CaptionPolicy.key(original),CaptionPolicy.key("• Mia: Baby, your mama is a genius."));
  assertEquals("ميا: أمك عبقرية.",CaptionPolicy.localize(original,"Mia: ميا: أمك عبقرية."));assertTrue(CaptionPolicy.sharesTurn("Lucia: No, stop!\nMia: I love you!","Mia: I love you!"));assertFalse(CaptionPolicy.sharesTurn("Lucia: We have 1 car.\nMia: We do not have 2 cars.","Lucia: We have 2 cars."));
 }
 @Test public void SourceGroundedTermsAndShortRepeatsKeepDistinctMeaning(){
  assertEquals("سلّم الطرد إلى كشك سيليريكا.",CaptionPolicy.localize("Deliver to the Cellerica stall.","سلّم الطرد إلى كشك Cellerica."));assertEquals("اسأل أحد السكان.",CaptionPolicy.localize("Ask a local resident.","اسأل أحد السكان."));
  assertEquals("حسناً، لاحقاً يا بريك",CaptionPolicy.repetition("Alright later, brec.","حسناً، لاحقاً يا بريك حسناً، لاحقاً يا بريك"));assertNotEquals(CaptionPolicy.key("Are you ready?"),CaptionPolicy.key("Are you ready."));
 }
 @Test public void PicturedObjectiveUsesTheExactReviewedInstruction(){assertEquals("ضع العبوات الناسفة عند أحد أبراج الاتصالات.",FormalArabic.ready("Plant the charges at one of the cell towers"));assertNull(FormalArabic.ready("He said plant the charges at one of the cell towers later."));}
 @Test public void ObjectiveUsesOneLineHeightAndExpandsSideways()throws Exception{
  JSONObject card=ReadingCards.card("mission","المهمة","instructions",ReadingCards.box(.1,.93,.9,.99),ReadingCards.box(.4,.91,.6,.99),true).put("fontSize",32).put("position","above");
  JSONObject value=CaptionPolicy.objective(card,"Plant the charges at one of the cell towers","ضع العبوات الناسفة عند أحد أبراج الاتصالات"),panel=value.getJSONObject("panel"),box=value.getJSONObject("output");
  assertEquals("objective",panel.getString("kind"));assertTrue(panel.getInt("height")<=60);assertTrue(box.getDouble("right")-box.getDouble("left")>.2);assertTrue(box.getDouble("bottom")<.93);assertEquals(1,panel.getJSONArray("cells").length());
 }
 @Test public void InventoryNeverUsesAPhoneProvider()throws Exception{
  assertTrue(CaptionPolicy.inventory("ITEMS\nWEAPONS\nUNARMED"));assertTrue(CaptionPolicy.inventory("KOZLOV\nACCURI\nHANDLII\nRANGE"));assertFalse(CaptionPolicy.inventory("The weapons are in the car."));
  JSONObject phone=phone("phone");ReadingCards.save(c,new JSONArray().put(phone));List<String> requests=new ArrayList<>();PhoneAreas areas=new PhoneAreas(c,s->{requests.add(s);return CompletableFuture.completedFuture("ترجمة");},v->{},null);
  accept(areas,0,Arrays.asList(row("ITEMS",.03f,"#EEEEEE"),row("WEAPONS",.25f,"#EEEEEE"),row("UNARMED",.45f,"#EEEEEE")));advance(200);accept(areas,0,Arrays.asList(row("ITEMS",.03f,"#EEEEEE"),row("WEAPONS",.25f,"#EEEEEE")));assertTrue(requests.isEmpty());areas.close();
 }
 @Test public void ACompletePhoneReadingWinsEvenWithoutSharedTextOrOverlappingCrops()throws Exception{
  JSONObject a=phone("car").put("source",ReadingCards.box(0,0,.3,1)),b=phone("phone").put("source",ReadingCards.box(.5,0,1,1));ReadingCards.save(c,new JSONArray().put(a).put(b));
  List<JSONObject> outputs=new ArrayList<>();Map<String,CompletableFuture<String>> pending=new HashMap<>();PhoneAreas areas=new PhoneAreas(c,s->{CompletableFuture<String> f=new CompletableFuture<>();pending.put(s,f);return f;},outputs::add,null);
  List<PhoneAreas.Row> shortRead=Arrays.asList(row("Jason",.03f,"#EEEEEE"),row("Wait for me at the car.",.3f,"#EEEEEE"));accept(areas,0,shortRead);advance(200);accept(areas,0,shortRead);
  List<PhoneAreas.Row> full=Arrays.asList(row("Jason",.03f,"#EEEEEE"),row("Almost there!",.25f,"#99BBFF"),row("I will come meet you.",.5f,"#EEEEEE"));accept(areas,1,full);advance(200);accept(areas,1,full);
  pending.get("Almost there!").complete("أوشكت على الوصول!");pending.get("Wait for me at the car.").complete("انتظرني عند السيارة.");
  assertTrue(outputs.stream().anyMatch(v->v.optString("id").equals("phone")&&!v.optBoolean("clear")));assertFalse(outputs.stream().anyMatch(v->v.optString("id").equals("car")&&!v.optBoolean("clear")));areas.close();
 }
 @Test public void BluePhoneBubbleExpandsWithoutMovingItsRightEdge()throws Exception{
  ReadingCards.save(c,new JSONArray().put(phone("phone")));List<JSONObject> outputs=new ArrayList<>();PhoneAreas areas=new PhoneAreas(c,s->CompletableFuture.completedFuture("لدي بعض الأمور التي يجب أن أنهيها الآن، لكنني سأبدأ البحث لاحقًا."),outputs::add,null);
  PhoneAreas.Row message=row("Got a few things to take care of right now, but will get searching later.",.25f,"#99BBFF");message.box=new RectF(.65f,.25f,.95f,.36f);List<PhoneAreas.Row> rows=Arrays.asList(row("Jason",.03f,"#EEEEEE"),message);accept(areas,0,rows);advance(200);accept(areas,0,rows);
  JSONObject result=outputs.get(outputs.size()-1),cell=result.getJSONObject("panel").getJSONArray("cells").getJSONObject(1),box=cell.getJSONObject("box");assertEquals(.95,box.getDouble("right"),.001);assertTrue(box.getDouble("right")-box.getDouble("left")>.3);assertEquals("#99BBFF",cell.getString("background"));areas.close();
 }
 @Test public void NotificationReadGraceIsBoundedAndIndependentOfDialogue()throws Exception{
  JSONObject notice=ReadingCards.card("notice","تنبيه","notification",ReadingCards.box(0,0,1,1),ReadingCards.box(.6,.3,.95,.6),true).put("notificationHoldMs",1200);ReadingCards.save(c,new JSONArray().put(notice));List<JSONObject> outputs=new ArrayList<>();PhoneAreas areas=new PhoneAreas(c,s->CompletableFuture.completedFuture("سألتقي بك عند المتجر."),outputs::add,null);
  List<PhoneAreas.Row> rows=Arrays.asList(row("Andy",.03f,"#EEEEEE"),row("I will meet you at the store.",.25f,"#EEEEEE"));accept(areas,0,rows);advance(200);accept(areas,0,rows);advance(600);accept(areas,0,Collections.emptyList());assertFalse(outputs.stream().anyMatch(v->v.optBoolean("clear")));advance(800);accept(areas,0,Collections.emptyList());assertTrue(outputs.stream().anyMatch(v->v.optBoolean("clear")));areas.close();
 }
 private static JSONObject phone(String id)throws Exception{return ReadingCards.card(id,id,"phone",ReadingCards.box(0,0,1,1),ReadingCards.box(.1,.1,.45,.9),true);}
 private static PhoneAreas.Row row(String s,float top,String color){return new PhoneAreas.Row(s,new RectF(.1f,top,.9f,top+.06f),color,"#20232A",false);}
 private static void advance(int ms){org.robolectric.shadows.ShadowSystemClock.advanceBy(java.time.Duration.ofMillis(ms));}
 private static void accept(PhoneAreas areas,int index,List<PhoneAreas.Row> rows)throws Exception{Field f=PhoneAreas.class.getDeclaredField("states");f.setAccessible(true);Object state=((List<?>)f.get(areas)).get(index);Field g=state.getClass().getDeclaredField("generation");g.setAccessible(true);Method m=PhoneAreas.class.getDeclaredMethod("accept",state.getClass(),long.class,List.class);m.setAccessible(true);m.invoke(areas,state,g.getLong(state),new ArrayList<>(rows));}
}
