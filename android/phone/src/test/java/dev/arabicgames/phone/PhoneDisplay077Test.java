package dev.arabicgames.phone;
import android.app.*;import android.content.*;import android.content.pm.*;import android.graphics.*;import android.os.*;import android.view.*;import android.widget.*;
import org.json.*;import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;import org.robolectric.annotation.*;import java.time.Duration;import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35) @GraphicsMode(GraphicsMode.Mode.NATIVE)
public class PhoneDisplay077Test {
 @Before public void reset(){Context c=RuntimeEnvironment.getApplication();c.getSharedPreferences("reading",0).edit().clear().commit();Status.areaCaptions.clear();Status.arabic="";}
 private static void layout(View v,int w,int h){v.measure(View.MeasureSpec.makeMeasureSpec(w,View.MeasureSpec.EXACTLY),View.MeasureSpec.makeMeasureSpec(h,View.MeasureSpec.EXACTLY));v.layout(0,0,w,h);}
 private static JSONObject line(String id,String text,double top)throws Exception{return new JSONObject().put("id",id).put("revision",1).put("text",text).put("duration",3500).put("fontSize",28).put("background",72).put("appearance",new JSONObject().put("font","tajawal").put("align","center")).put("output",ReadingCards.box(.1,top,.9,Math.min(1,top+.25)));}
 private static void snapshot(View v,String name)throws Exception{Bitmap b=Bitmap.createBitmap(v.getWidth(),v.getHeight(),Bitmap.Config.ARGB_8888);v.draw(new Canvas(b));java.io.File dir=new java.io.File("build/ui-previews");dir.mkdirs();try(java.io.OutputStream out=new java.io.FileOutputStream(new java.io.File(dir,name))){b.compress(Bitmap.CompressFormat.PNG,100,out);}b.recycle();}
 @Test public void dialogueBackdropHugsShortTextInsteadOfPaintingTheWholeCard()throws Exception{
  AreaCaptionLayer layer=new AreaCaptionLayer(RuntimeEnvironment.getApplication());layout(layer,1080,608);layer.apply(line("dialogue","لوسيا: أين أنت؟",.6));layout(layer,1080,608);TextView label=(TextView)layer.getChildAt(0);
  assertEquals(1f,label.getAlpha(),0);assertTrue(label.getWidth()<500);assertTrue(label.getHeight()<95);assertTrue(label.getTextSize()>=11);assertTrue(label.getTextSize()<40);assertTrue(label.getTop()>=360);snapshot(layer,"077-dialogue-tight.png");
 }
 @Test public void missionIsOneLineEvenWithTallSavedOutputAndDoesNotResizeDialogue()throws Exception{
  AreaCaptionLayer layer=new AreaCaptionLayer(RuntimeEnvironment.getApplication());layout(layer,480,270);layer.apply(line("dialogue","جيسون: سنلتقي عند الباب.",.58));JSONObject value=line("mission","سلّم الطرد إلى كشك سيليريكا.",.88);value.put("panel",new JSONObject().put("kind","objective").put("width",700).put("height",50).put("cells",new JSONArray()));layer.apply(value);layout(layer,480,270);
  TextView mission=(TextView)layer.getChildAt(1),dialogue=(TextView)layer.getChildAt(0);assertEquals(1,mission.getMaxLines());assertEquals(1,mission.getLineCount());assertTrue(mission.getHeight()<35);assertTrue(mission.getBottom()<=270);assertTrue(dialogue.getBottom()<mission.getTop());assertTrue(dialogue.getText().toString().contains("جيسون"));snapshot(layer,"077-dialogue-and-mission.png");
 }
 @Test public void captionsRetainShapeAcrossPreviewAndFullscreenWithoutOverwritingSettings()throws Exception{
  Context c=RuntimeEnvironment.getApplication();String before=ReadingCards.load(c).toString();AreaCaptionLayer layer=new AreaCaptionLayer(c);layout(layer,480,270);layer.apply(line("dialogue","لوسيا: افتح الباب.",.6));layout(layer,480,270);assertTrue(layer.getChildAt(0).getHeight()<40);layout(layer,1920,1080);assertTrue(layer.getChildAt(0).getHeight()<120);assertEquals(before,ReadingCards.load(c).toString());Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(3600));layout(layer,480,270);assertTrue(layer.getChildCount()==0||layer.getChildAt(0).getVisibility()!=View.VISIBLE);
 }
 @Test public void everyLiveToolHasANonOccludingManifestThemeBeforeItsOnCreate()throws Exception{
  Context c=RuntimeEnvironment.getApplication();for(Class<?> page:new Class<?>[]{MainActivity.class,AiSettingsActivity.class,ReadingCardsActivity.class,TimingActivity.class,HistoryActivity.class,SourcePathsActivity.class,SecondScreenActivity.class,LocalModelsActivity.class,MoreActivity.class,dev.arabicgames.update.UpdateActivity.class}){
   ActivityInfo info=c.getPackageManager().getActivityInfo(new ComponentName(c,page),0);assertEquals(page.getSimpleName(),R.style.LiveToolsPanel,info.getThemeResource());android.content.res.Resources.Theme theme=c.getResources().newTheme();theme.applyStyle(info.getThemeResource(),true);android.content.res.TypedArray attrs=theme.obtainStyledAttributes(new int[]{android.R.attr.windowIsTranslucent,android.R.attr.windowIsFloating});assertTrue(page.getSimpleName(),attrs.getBoolean(0,false));assertTrue(attrs.getBoolean(1,false));attrs.recycle();
  }
 }
 @Test public void settingsNavigationKeepsTheOriginalBrowserAndReadingGeneration()throws Exception{
  try(var player=Robolectric.buildActivity(XboxActivity.class).setup()){
   XboxActivity xbox=player.get();layout(xbox.getWindow().getDecorView(),360,780);Object browser=org.robolectric.util.ReflectionHelpers.getField(xbox,"browser");dev.arabicgames.ReadingSession session=org.robolectric.util.ReflectionHelpers.getField(xbox,"reading");session.start();int generation=session.generation();LiveTools.open(xbox,ReadingCardsActivity.class);Intent intent=Shadows.shadowOf(xbox).getNextStartedActivityForResult().intent;player.pause();
   try(var cards=Robolectric.buildActivity(ReadingCardsActivity.class,intent).setup()){
    LiveTools.open(cards.get(),AiSettingsActivity.class);assertTrue(Shadows.shadowOf(cards.get()).getNextStartedActivityForResult().intent.getBooleanExtra(LiveTools.PANEL,false));assertTrue(session.active());assertEquals(generation,session.generation());assertSame(browser,org.robolectric.util.ReflectionHelpers.getField(xbox,"browser"));snapshot(xbox.getWindow().getDecorView(),"077-live-player-under-tools.png");
   }
  }
 }
 @Test public void pairingApprovalCanAppearOnXboxWithoutReturningHome()throws Exception{
  RelayServer relay=new RelayServer("12345678",0);String ticket="abcdef0123456789abcdef0123456789";
  fi.iki.elonen.NanoHTTPD.IHTTPSession request=(fi.iki.elonen.NanoHTTPD.IHTTPSession)java.lang.reflect.Proxy.newProxyInstance(getClass().getClassLoader(),new Class[]{fi.iki.elonen.NanoHTTPD.IHTTPSession.class},(p,m,a)->switch(m.getName()){case "getMethod"->fi.iki.elonen.NanoHTTPD.Method.GET;case "getRemoteIpAddress"->"192.168.43.25";case "getUri"->"/pair";case "getParms"->java.util.Map.of("ticket",ticket);case "getHeaders"->java.util.Map.of();default->null;});
  try(var player=Robolectric.buildActivity(XboxActivity.class).setup()){relay.serve(request);PairingPrompt prompt=new PairingPrompt();prompt.check(player.get());AlertDialog dialog=org.robolectric.shadows.ShadowAlertDialog.getLatestAlertDialog();assertNotNull(dialog);dialog.getButton(AlertDialog.BUTTON_POSITIVE).performClick();Shadows.shadowOf(Looper.getMainLooper()).idle();String body=new String(relay.serve(request).getData().readAllBytes(),java.nio.charset.StandardCharsets.UTF_8);assertTrue(body.contains("12345678"));}finally{relay.stop();}
 }
 @Test public void cardPreviewShowsOnlyItsSelectedCaptionWithTheSameRenderer()throws Exception{
  Context c=RuntimeEnvironment.getApplication();JSONObject card=ReadingCards.dialogue(c);Status.areaCaptions.put("dialogue",line("dialogue","لوسيا: أين أنت؟",.6));Status.areaCaptions.put("mission",line("mission","سلّم الطرد.",.85));CardPreview preview=new CardPreview(c,card,Ui.ACCENT,()->{});layout(preview,480,270);snapshot(preview,"077-reading-preview.png");AreaCaptionLayer layer=org.robolectric.util.ReflectionHelpers.getField(preview,"captions");assertEquals(1,layer.getChildCount());assertTrue(((TextView)layer.getChildAt(0)).getText().toString().contains("لوسيا"));
 }
 @Test public void phoneNotificationAndMapKeepSeparatePanelsAndSourceBubbleColors()throws Exception{
  Context c=RuntimeEnvironment.getApplication();AreaCaptionLayer layer=new AreaCaptionLayer(c);layout(layer,1280,720);
  for(String kind:new String[]{"phone","notification","spatial"}){JSONArray cells=new JSONArray();cells.put(new JSONObject().put("text","جيسون").put("heading",true).put("box",ReadingCards.box(.05,.01,.95,.1)).put("lineHeight",.045).put("foreground","#151515").put("background","#F2F2F2"));cells.put(new JSONObject().put("text","سألتقي بك عند الباب.").put("bubble",true).put("box",ReadingCards.box(.08,.15,.94,.40)).put("lineHeight",.07).put("foreground","#FFFFFF").put("background","#2489EC"));JSONObject data=line(kind,"سألتقي بك عند الباب.",.1).put("panel",new JSONObject().put("kind",kind).put("width",360).put("height",600).put("cells",cells)).put("output",kind.equals("phone")?ReadingCards.box(.04,.04,.32,.88):kind.equals("notification")?ReadingCards.box(.55,.05,.96,.35):ReadingCards.box(.55,.42,.96,.75));layer.apply(data);}
  layout(layer,1280,720);assertEquals(3,layer.getChildCount());FrameLayout phone=(FrameLayout)((FrameLayout)layer.getChildAt(0)).getChildAt(0);assertEquals(android.graphics.Color.WHITE,((TextView)phone.getChildAt(1)).getCurrentTextColor());layer.apply(new JSONObject().put("id","spatial").put("revision",2).put("clear",true));assertEquals(2,layer.getChildCount());snapshot(layer,"077-phone-and-notification.png");
 }
 @Test public void localAddressSelectionPrefersHotspotAndWifiOverVpn(){assertTrue(Status.networkRank("ap0")<Status.networkRank("wlan0"));assertTrue(Status.networkRank("wlan0")<Status.networkRank("tun0"));assertTrue(Status.networkRank("eth0")<Status.networkRank("rmnet_data0"));}
}
