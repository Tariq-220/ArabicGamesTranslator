// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.content.*;import android.graphics.*;import android.view.*;import android.widget.*;import org.json.*;import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;import org.robolectric.annotation.*;import java.util.*;import java.net.*;import java.io.*;import java.nio.charset.StandardCharsets;import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35) @GraphicsMode(GraphicsMode.Mode.NATIVE)
public class PhoneRepair086Test {
 @Before public void reset(){RuntimeEnvironment.getApplication().getSharedPreferences("reading",0).edit().clear().commit();Status.areaCaptions.clear();CardDiagnostics.reset();}
 static void layout(View v,int w,int h){v.measure(View.MeasureSpec.makeMeasureSpec(w,View.MeasureSpec.EXACTLY),View.MeasureSpec.makeMeasureSpec(h,View.MeasureSpec.EXACTLY));v.layout(0,0,w,h);}
 @Test public void liveCardsUseShortLeasesAndFreshInstallGetsThePhoneLayout()throws Exception{
  assertTrue(PhoneAreas.liveLease("instructions",15_000)<=2100);
  assertTrue(PhoneAreas.liveLease("phone",8000)<=3200);
  assertTrue(PhoneAreas.liveLease("menu",6000)<=3200);
  JSONArray profile=WindowsLayout.approved(RuntimeEnvironment.getApplication());
  boolean menu=false,controls=false;
  for(int index=0;index<profile.length();index++){
   JSONObject card=profile.getJSONObject(index);
   if("menu".equals(card.optString("kind")))menu=card.optBoolean("enabled")&&"paddle".equals(card.optString("ocrReader"));
   if("controls".equals(card.optString("kind")))controls=card.optBoolean("enabled");
  }
  assertTrue(menu);
  assertTrue(controls);
  assertEquals(0,DialogueRegion.liveSettle("Jason: We can take the shortcut",120,true));
  assertTrue(DialogueRegion.liveSettle("Jason: We can take the",120,true)>0);
 }
 @Test public void groupedControlPromptsKeepIndividualLabels(){
  String row="PHOTO STUDIO X SELECT A BACK B";
  List<int[]> labels=PhoneAreas.controlParts(row);
  assertEquals(List.of("PHOTO STUDIO","SELECT","BACK"),
      labels.stream().map(box->row.substring(box[0],box[1])).toList());
  assertTrue(PhoneAreas.controlParts("I will select a place and send a message").isEmpty());
  assertTrue(PhoneAreas.controlPosition(new RectF(.78f,.73f,.90f,.76f),.894f,"Recenter"));
  assertFalse(PhoneAreas.controlPosition(new RectF(.62f,.73f,.71f,.76f),.894f,"Back"));
 }
 @Test public void expandKeepsTheCardEditorVisibleAndHidesTheSettings(){
  try(var cards=Robolectric.buildActivity(ReadingCardsActivity.class).setup()){
   Activity activity=cards.get();View root=activity.getWindow().getDecorView();layout(root,412,892);
   View preview=root.findViewWithTag("card-preview-host"),settings=root.findViewWithTag("card-settings");
   int compact=preview.getHeight();
   root.findViewWithTag("expand-card-preview").performClick();layout(root,412,892);
   assertEquals(View.GONE,settings.getVisibility());assertTrue(preview.getHeight()>compact);
   assertEquals(1,count(root,CardPreview.class));
  }
 }
 static int count(View view,Class<?> type){int n=type.isInstance(view)?1:0;if(view instanceof ViewGroup)for(int i=0;i<((ViewGroup)view).getChildCount();i++)n+=count(((ViewGroup)view).getChildAt(i),type);return n;}
 @Test public void dialogueIgnoresSideTextAndCompleteLinesAvoidAnExtraCapture(){float[] roi={.1f,.62f,.8f,.35f};assertFalse(DialogueRegion.central(new Rect(0,20,50,40),1000,300,roi));assertFalse(DialogueRegion.central(new Rect(950,20,1000,40),1000,300,roi));assertTrue(DialogueRegion.central(new Rect(200,20,800,40),1000,300,roi));assertEquals(0,DialogueRegion.settle("Lucia: Move!",120));assertEquals(120,DialogueRegion.settle("Lucia: Move over to",120));assertEquals(0,DialogueRegion.settle("Lucia: Move over to",0));}
 @Test public void rendererHasNoWhitePageAndManualFontUsesVideoUnits()throws Exception{AreaCaptionLayer layer=new AreaCaptionLayer(RuntimeEnvironment.getApplication());layout(layer,1280,720);JSONObject data=area("phone",1);data.put("panel",new JSONObject().put("kind","phone").put("width",400).put("height",600).put("cells",new JSONArray().put(new JSONObject().put("text","رسالة عربية واضحة").put("background","#37AADA").put("foreground","#FFFFFF").put("bubble",true).put("box",ReadingCards.box(.1,.2,.9,.4)))));layer.apply(data);layout(layer,1280,720);FrameLayout canvas=(FrameLayout)((FrameLayout)layer.getChildAt(0)).getChildAt(0);assertNull(canvas.getBackground());TextView label=(TextView)canvas.getChildAt(0);assertTrue(label.getAutoSizeMaxTextSize()<=Math.round(28*1280/1920f)+1);}
 static JSONObject area(String id,int revision)throws Exception{return new JSONObject().put("id",id).put("revision",revision).put("text","ترجمة عربية "+id).put("duration",5000).put("fontSize",28).put("appearance",new JSONObject().put("matchSize",false)).put("output",ReadingCards.box(.1,.1,.4,.8));}
 @Test public void everyCardSurvivesReconnectAndPollingAndMissingCodeIsRejected()throws Exception{RelayServer relay=new RelayServer("12345678",0,50);relay.start(2000,false);try{
  for(String id:List.of("phone","car-phone","bike-phone","map","notice","mission","controls"))relay.area(area(id,1));
  String base="http://127.0.0.1:"+relay.getListeningPort();HttpURLConnection denied=(HttpURLConnection)new URL(base+"/latest").openConnection();assertEquals(403,denied.getResponseCode());denied.disconnect();
  HttpURLConnection poll=(HttpURLConnection)new URL(base+"/latest?code=12345678").openConnection();try(InputStream in=poll.getInputStream()){JSONObject payload=new JSONObject(new String(in.readAllBytes(),StandardCharsets.UTF_8));assertEquals(7,payload.getJSONArray("areas").length());assertTrue(payload.has("style"));}finally{poll.disconnect();}
  assertEquals(1,relay.clients());
  assertFalse(relay.hasStreamingScreen());
  HttpURLConnection stream=(HttpURLConnection)new URL(base+"/events?code=12345678").openConnection();stream.setReadTimeout(2000);try(BufferedReader lines=new BufferedReader(new InputStreamReader(stream.getInputStream(),StandardCharsets.UTF_8))){Set<String> received=new HashSet<>();for(int i=0;i<7;i++){assertEquals("event: area",lines.readLine());received.add(new JSONObject(lines.readLine().substring(6)).getString("id"));assertEquals("",lines.readLine());}assertEquals(7,received.size());}finally{stream.disconnect();}
  relay.area(new JSONObject().put("id","map").put("clear",true));HttpURLConnection after=(HttpURLConnection)new URL(base+"/latest?code=12345678").openConnection();try(InputStream in=after.getInputStream()){assertEquals(6,new JSONObject(new String(in.readAllBytes(),StandardCharsets.UTF_8)).getJSONArray("areas").length());}finally{after.disconnect();}
 }finally{relay.stop();}}
 @Test public void pairingCodeAndProofMatchTheTVWithoutSendingProviderKeys()throws Exception{assertEquals("12345678",dev.arabicgames.TvCodeClient.normalize("١٢٣٤٥٦٧٨"));String proof=dev.arabicgames.TvCodeClient.proof("12345678","ab".repeat(16),"cd".repeat(16),"8787");assertEquals("92f17e93c7fb937cfe0d41ae9eabe8583dd7af577ea91b521776dd47fa541792",proof);assertNotEquals(proof,dev.arabicgames.TvCodeClient.proof("12345678","ab".repeat(16),"cd".repeat(16),"8787|phone"));}
 @Test public void previouslyLinkedTvCanPairWhenBroadcastsAreRejected()throws Exception{
  InetAddress television=InetAddress.getByName("192.168.1.55");
  String code="12345678",salt="cd".repeat(16);
  List<String> staged=new ArrayList<>();
  try(DatagramSocket socket=new DatagramSocket(){
   private String reply;
   @Override public void send(DatagramPacket packet)throws IOException{
    if(!television.equals(packet.getAddress()))throw new SocketException("Broadcast unavailable");
    String[] request=new String(packet.getData(),0,packet.getLength(),StandardCharsets.US_ASCII).split(" ");
    String nonce=request[1];
    if(request[0].equals("AGTV_DISCOVER_V1"))reply="AGTV_CHALLENGE_V1 "+nonce+" "+salt;
    else try{
     assertEquals(List.of(television.getHostAddress()),staged);
     assertEquals(dev.arabicgames.TvCodeClient.proof(code,nonce,salt,"8787|phone"),request[3]);
     reply="AGTV_OK_V1 "+nonce+" "+dev.arabicgames.TvCodeClient.proof(code,nonce,salt,"ok");
    }catch(Exception e){throw new IOException(e);}
   }
   @Override public void receive(DatagramPacket packet)throws IOException{
    if(reply==null)throw new SocketException("No reply");
    packet.setData(reply.getBytes(StandardCharsets.US_ASCII));
    packet.setAddress(television);
    packet.setPort(8789);
    reply=null;
   }
  }){
   assertEquals(television.getHostAddress(),dev.arabicgames.TvCodeClient.pair(code,8787,staged::add,socket,television.getHostAddress()));
  }
 }
 @Test public void sourceImageKeepsHighResolutionAndMapTextHasNoIconRequirement()throws Exception{Bitmap bitmap=Bitmap.createBitmap(1280,720,Bitmap.Config.ARGB_8888);bitmap.eraseColor(Color.BLUE);Canvas canvas=new Canvas(bitmap);Paint paint=new Paint();paint.setColor(Color.YELLOW);canvas.drawRect(30,30,60,60,paint);String encoded=CardSourceImage.make(bitmap,List.of());byte[] bytes=android.util.Base64.decode(encoded,0);Bitmap decoded=BitmapFactory.decodeByteArray(bytes,0,bytes.length);assertEquals(1280,decoded.getWidth());assertEquals(Color.YELLOW,decoded.getPixel(40,40));decoded.recycle();bitmap.recycle();assertEquals("رسمي",MapCardPolicy.ready("FORMAL"));assertTrue(MapCardPolicy.proof(List.of(DetectionParity070Test.row("TAKE OUT KITTY LITTER",.1f,.1f,.8f),DetectionParity070Test.row("ROCKRIDGE LAB",.1f,.2f,.8f),DetectionParity070Test.row("Find and destroy the lab.",.1f,.3f,.8f))));}
 @Test public void longBubbleTransportLosesNoWords(){String source="So we are on the same page. We got everything set on our end. I just need to hold until KG is ready to go. "+"All of this matters and must remain visible. ".repeat(30);List<String> chunks=MessageChunks.split(source);assertTrue(chunks.size()>4);assertEquals(source.trim().replaceAll("\\s+"," "),String.join(" ",chunks));assertTrue(chunks.stream().allMatch(t->t.length()<=800));}
 @Test public void recordedNoahAndJeremyDialogueUseTheFastCompleteLinePath(){assertEquals(0,DialogueRegion.settle("Noah: Watch the bridge up ahead!",120));assertEquals(0,DialogueRegion.settle("Jeremy: I see it, man. Chill.",120));assertFalse(PhoneAreas.dialogue("GOAL: Savings"));}
 @Test public void windowsControlsEnumIsSevenAndFreeTextIsSix()throws Exception{JSONObject dialogue=new JSONObject().put("Id","dialogue").put("Name","الحوار").put("Kind",0).put("Source",ReadingCards.box(.1,.7,.9,.95)).put("Output",ReadingCards.box(.1,.6,.9,.8));JSONObject controls=new JSONObject(dialogue.toString()).put("Id","controls").put("Kind",7);JSONObject text=new JSONObject(dialogue.toString()).put("Id","extra").put("Kind",6);JSONArray imported=WindowsLayout.parse(new JSONObject().put("Schema",1).put("Areas",new JSONArray().put(dialogue).put(controls).put(text)).toString());assertEquals("controls",imported.getJSONObject(1).getString("kind"));assertEquals("text",imported.getJSONObject(2).getString("kind"));}
}
