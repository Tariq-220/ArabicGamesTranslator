package dev.arabicgames.phone;
import android.app.*;import android.content.*;import android.graphics.*;import android.os.*;import android.view.*;import android.widget.*;
import org.json.*;import org.junit.*;import org.junit.runner.RunWith;import org.robolectric.*;import org.robolectric.annotation.*;import org.robolectric.util.ReflectionHelpers;
import java.time.Duration;import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35) @GraphicsMode(GraphicsMode.Mode.NATIVE)
public class PhoneDashboard076Test {
 @Before public void reset(){RuntimeEnvironment.getApplication().getSharedPreferences("reading",0).edit().clear().commit();Status.areaCaptions.clear();Status.arabic="";}
 private static void layout(Activity a,int w,int h){View root=a.getWindow().getDecorView();root.measure(View.MeasureSpec.makeMeasureSpec(w,View.MeasureSpec.EXACTLY),View.MeasureSpec.makeMeasureSpec(h,View.MeasureSpec.EXACTLY));root.layout(0,0,w,h);}
 private static Button button(View v,String text){if(v instanceof Button&&text.contentEquals(((Button)v).getText()))return(Button)v;if(v instanceof ViewGroup)for(int i=0;i<((ViewGroup)v).getChildCount();i++){Button b=button(((ViewGroup)v).getChildAt(i),text);if(b!=null)return b;}return null;}
 private static void snapshot(Activity a,String name){View v=a.getWindow().getDecorView();Bitmap b=Bitmap.createBitmap(v.getWidth(),v.getHeight(),Bitmap.Config.ARGB_8888);v.draw(new Canvas(b));try{java.io.File dir=new java.io.File("build/ui-previews");dir.mkdirs();try(java.io.OutputStream out=new java.io.FileOutputStream(new java.io.File(dir,name))){b.compress(Bitmap.CompressFormat.PNG,100,out);}}catch(Exception e){throw new AssertionError(e);}finally{b.recycle();}}
 @Test @Config(qualifiers="w360dp-h780dp-port") public void sessionStripDistinguishesPhoneOutputAndEngineErrorsWithoutStartingATest(){
  Context context=RuntimeEnvironment.getApplication();
  context.getSharedPreferences("reading",0).edit().putString("displayTarget","phone").commit();
  Status.reportEngine(AiPreferences.provider(context),"اختبار خطأ المحرك");
  try(var c=Robolectric.buildActivity(MainActivity.class).setup()){
   MainActivity a=c.get();layout(a,360,780);
   ViewGroup strip=a.getWindow().getDecorView().findViewWithTag("session-status");
   assertNotNull(strip);assertEquals(4,strip.getChildCount());
   assertTrue(strip.getContentDescription().toString().contains("على الجوال"));
   assertTrue(strip.getContentDescription().toString().contains("خطأ بالمحرك"));
   while(Shadows.shadowOf(a).getNextStartedActivity()!=null){} // Ignore first-launch onboarding.
   assertTrue(strip.performClick());
   assertNull(Shadows.shadowOf(a).getNextStartedService());
   AlertDialog panel=org.robolectric.shadows.ShadowAlertDialog.getLatestAlertDialog();
   Button next=panel.getButton(android.content.DialogInterface.BUTTON_POSITIVE);
   assertEquals("فتح المترجم",next.getText().toString());
   assertTrue(next.performClick());
   Shadows.shadowOf(Looper.getMainLooper()).idle();
   assertEquals(AiSettingsActivity.class.getName(),Shadows.shadowOf(a).getNextStartedActivity().getComponent().getClassName());
  }finally{Status.clearEngine(null);}
 }
 @Test @Config(qualifiers="w360dp-h780dp-port") public void homeHasPictureThenControlsAndFiveFixedDestinations(){try(var c=Robolectric.buildActivity(MainActivity.class).setup()){MainActivity a=c.get();layout(a,360,780);View root=a.getWindow().getDecorView();View preview=root.findViewWithTag("home-preview");assertNotNull(preview);assertTrue(preview.getHeight()>100);ViewGroup nav=root.findViewWithTag("shared-bottom-nav");assertEquals(5,nav.getChildCount());assertTrue("navigation must not inherit bitmap height",nav.getHeight()<=Ui.dp(a,88));for(String label:new String[]{"الرئيسية","المترجم","المصدر","العرض على","المزيد"})assertNotNull(button(nav,label));Button start=button(root,"ابدأ الترجمة  ▶");assertNotNull(start);Rect visible=new Rect();assertTrue(start.getGlobalVisibleRect(visible));assertEquals(start.getHeight(),visible.height());snapshot(a,"076-home-portrait.png");}}
 @Test @Config(qualifiers="w360dp-h780dp-port") public void clearedFrameRemovesStalePreviewWithoutChangingSavedSettings(){
  Context context=RuntimeEnvironment.getApplication();
  context.getSharedPreferences("reading",0).edit().putString("playerSource","ps5").commit();
  JSONArray saved=ReadingCards.load(context);
  String original=saved.toString();
  context.getSharedPreferences("reading",0).edit().putString(ReadingCards.KEY,original).commit();
  Bitmap sample=Bitmap.createBitmap(4,4,Bitmap.Config.ARGB_8888);
  PhoneVideoPreview.latest=sample;
  try(var c=Robolectric.buildActivity(MainActivity.class).setup()){
   MainActivity a=c.get();
   ImageView preview=a.findViewById(android.R.id.content).findViewWithTag("home-live-frame");
   assertNotNull(preview.getDrawable());
   HomeDashboard home=ReflectionHelpers.getField(a,"home");
   PhoneVideoPreview.clear();home.refresh();
   assertNull(preview.getDrawable());
   assertEquals("ps5",SourcePathsActivity.selected(a));
   assertEquals(original,context.getSharedPreferences("reading",0).getString(ReadingCards.KEY,""));
   ViewGroup nav=a.findViewById(android.R.id.content).findViewWithTag("shared-bottom-nav");
   assertTrue(button(nav,"الرئيسية").isSelected());
  }finally{PhoneVideoPreview.clear();sample.recycle();}
 }
 @Test @Config(qualifiers="w360dp-h780dp-port") public void settingsKeepTheSameXboxPlayerAndLeaveItsPictureVisible(){try(var c=Robolectric.buildActivity(XboxActivity.class).setup()){XboxActivity a=c.get();layout(a,360,780);Object browser=ReflectionHelpers.getField(a,"browser");dev.arabicgames.ReadingSession reading=ReflectionHelpers.getField(a,"reading");reading.start();int generation=reading.generation();LiveTools.open(a,AiSettingsActivity.class);Intent intent=Shadows.shadowOf(a).getNextStartedActivityForResult().intent;assertTrue(intent.getBooleanExtra(LiveTools.PANEL,false));c.pause();assertTrue(reading.active());try(var settings=Robolectric.buildActivity(AiSettingsActivity.class,intent).setup()){assertFalse((settings.get().getWindow().getAttributes().flags&android.view.WindowManager.LayoutParams.FLAG_DIM_BEHIND)!=0);assertSame(browser,ReflectionHelpers.getField(a,"browser"));assertEquals(generation,reading.generation());assertTrue(reading.active());assertNotNull(settings.get().findViewById(android.R.id.content).findViewWithTag("shared-bottom-nav"));}snapshot(a,"076-xbox-preview-controls.png");}}
 @Test public void actualAppBackgroundStillPausesOcrWithoutDestroyingThePlayer(){try(var c=Robolectric.buildActivity(XboxActivity.class).setup()){XboxActivity a=c.get();dev.arabicgames.ReadingSession reading=ReflectionHelpers.getField(a,"reading");reading.start();Object browser=ReflectionHelpers.getField(a,"browser");LiveTools.open(a,ReadingCardsActivity.class);LiveTools.background();assertFalse(reading.active());try(var tools=Robolectric.buildActivity(ReadingCardsActivity.class,new Intent().putExtra(LiveTools.PANEL,true)).setup()){LiveTools.foreground(tools.get());assertTrue(reading.active());assertSame(browser,ReflectionHelpers.getField(a,"browser"));}}}
 @Test public void nativePlayerAlsoUsesTheFiveDestinationsAndSharedLiveTools(){try(var c=Robolectric.buildActivity(NativeVideoActivity.class).setup()){NativeVideoActivity a=c.get();layout(a,360,780);assertSame(a,LiveTools.player());LiveTools.open(a,TimingActivity.class);assertTrue(Shadows.shadowOf(a).getNextStartedActivityForResult().intent.getBooleanExtra(LiveTools.PANEL,false));assertNotNull(a.findViewById(android.R.id.content).findViewWithTag("live-player"));}}
 @Test public void windowsImportPreservesExactBoxesFontsEnabledFlagsAndPreviousBackup()throws Exception{
  Context c=RuntimeEnvironment.getApplication();String previous=ReadingCards.load(c).toString();JSONObject doc=new JSONObject().put("Schema",1);JSONArray areas=new JSONArray();JSONObject dialogue=new JSONObject().put("Id","dialogue").put("Name","الحوار").put("Kind",0).put("Enabled",true).put("FontSize",36).put("Background",65).put("Source",new JSONObject("{\"Left\":0.11,\"Top\":0.72,\"Right\":0.91,\"Bottom\":0.90}")).put("Output",new JSONObject("{\"Left\":0.15,\"Top\":0.60,\"Right\":0.85,\"Bottom\":0.77}")).put("Appearance",new JSONObject().put("Font","tajawal").put("MatchSize",false).put("Align","center").put("Backdrop","game"));areas.put(dialogue);JSONObject phone=new JSONObject(dialogue.toString()).put("Id","phone-custom").put("Kind",1).put("Name","جوال السيارة").put("Enabled",false).put("Variant","car");areas.put(phone);doc.put("Areas",areas);assertEquals(2,WindowsLayout.apply(c,doc.toString()));JSONArray saved=ReadingCards.load(c);assertEquals(36,saved.getJSONObject(0).getInt("fontSize"));assertEquals("tajawal",saved.getJSONObject(0).getString("font"));assertEquals(.15,saved.getJSONObject(0).getJSONObject("output").getDouble("left"),.0001);assertFalse(saved.getJSONObject(1).getBoolean("enabled"));assertEquals(previous,c.getSharedPreferences("reading",0).getString("cards-before-windows-import-076",""));assertEquals(saved.toString(),c.getSharedPreferences("reading",0).getString(ReadingCards.BASE,""));}
 @Test public void malformedWindowsImportDoesNotOverwriteCurrentSettings()throws Exception{Context c=RuntimeEnvironment.getApplication();String before=ReadingCards.load(c).toString();assertThrows(JSONException.class,()->WindowsLayout.apply(c,"{\"Schema\":1,\"Areas\":[]}"));assertEquals(before,ReadingCards.load(c).toString());}
 @Test public void dialogueFontRescalesWithThePictureAndExpiredCaptionCannotReturnAfterResize()throws Exception{Context c=RuntimeEnvironment.getApplication();AreaCaptionLayer layer=new AreaCaptionLayer(c);layer.layout(0,0,1920,1080);JSONObject value=new JSONObject().put("id","dialogue").put("revision",1).put("text","هذه جملة عربية واضحة.").put("fontSize",32).put("duration",3000).put("output",ReadingCards.box(.1,.6,.9,.8));layer.apply(value);assertEquals(32,((TextView)layer.getChildAt(0)).getTextSize(),.01);value.put("revision",2);layer.apply(value);layer.layout(0,0,480,270);assertTrue(((TextView)layer.getChildAt(0)).getTextSize()<=8.1f);Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMillis(3100));layer.layout(0,0,960,540);assertTrue(layer.getChildCount()==0||layer.getChildAt(0).getVisibility()!=View.VISIBLE);}
 @Test public void fallbackUsesVideoPixelsInsteadOfLargePhoneSpUnits(){Context c=RuntimeEnvironment.getApplication();FrameLayout player=new FrameLayout(c);TextView text=new TextView(c);player.addView(text);player.layout(0,0,480,270);Ui.fallbackCaption(player,text,c);assertEquals(5.5f,text.getTextSize(),.1f);}
 @Test public void cloudCaptureFollowsTheConfiguredFpsAndDoesNotUseTheOldFixedTwoHundredMs(){Context c=RuntimeEnvironment.getApplication();AiPreferences.clearSession();AiPreferences.prefs(c).edit().putString("provider",AiPreferences.DEEPL).apply();c.getSharedPreferences("reading",0).edit().putInt("captureFps",20).putInt("previewFps",5).apply();assertEquals(50,ReadingOptions.frameMs(c));assertEquals(5,c.getSharedPreferences("reading",0).getInt("previewFps",0));}
}
