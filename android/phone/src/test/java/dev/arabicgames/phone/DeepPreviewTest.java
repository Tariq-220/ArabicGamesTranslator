// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.os.Looper;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.Spinner;
import android.widget.TextView;
import dev.arabicgames.update.UpdateActivity;
import java.nio.file.Files;
import java.nio.file.Path;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.Shadows;
import org.robolectric.annotation.Config;
import org.robolectric.annotation.GraphicsMode;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35,qualifiers="w360dp-h780dp-port")
@GraphicsMode(GraphicsMode.Mode.NATIVE)
public class DeepPreviewTest {
 private static void measure(View root,int height) {
  root.measure(View.MeasureSpec.makeMeasureSpec(360,View.MeasureSpec.EXACTLY),View.MeasureSpec.makeMeasureSpec(height,View.MeasureSpec.EXACTLY));
  root.layout(0,0,360,height);
 }
 private static void capture(Activity a,String id,int height)throws Exception{
  View root=a.getWindow().getDecorView();measure(root,height);
  Bitmap image=Bitmap.createBitmap(360,height,Bitmap.Config.ARGB_8888);
  try{
   root.draw(new Canvas(image));
   Path dir=Path.of("build","ui-previews");Files.createDirectories(dir);
   try(var out=Files.newOutputStream(dir.resolve(id+".png"))){assertTrue(image.compress(Bitmap.CompressFormat.PNG,100,out));}
  }finally{image.recycle();}
 }
 private static View named(View root,String label){
  if(root instanceof TextView v&&label.contentEquals(v.getText()))return v;
  if(root instanceof ViewGroup children)for(int i=0;i<children.getChildCount();i++){
   View hit=named(children.getChildAt(i),label);if(hit!=null)return hit;
  }
  return null;
 }
 private static void reset(){
  Context context=RuntimeEnvironment.getApplication();
  context.getSharedPreferences("updates",0).edit().putBoolean("automatic",false).commit();
  context.getSharedPreferences("reading",0).edit().clear().commit();
  AiPreferences.prefs(context).edit().clear().commit();AiPreferences.clearSession();
 }
 @Test public void engineShowsOnlyControlsForItsCurrentProvider()throws Exception{
  reset();
  try(var c=Robolectric.buildActivity(AiSettingsActivity.class).setup()){
   Activity a=c.get();View root=a.getWindow().getDecorView();measure(root,780);Shadows.shadowOf(Looper.getMainLooper()).idle();
   assertEquals(View.GONE,root.findViewWithTag("api-key").getVisibility());
   assertEquals(View.GONE,root.findViewWithTag("model-choice").getVisibility());
   capture(a,"deep-engine-local",780);
   Spinner engines=root.findViewWithTag("api-provider");
   engines.setSelection(3);measure(root,860);Shadows.shadowOf(Looper.getMainLooper()).idle();
   assertEquals(View.VISIBLE,root.findViewWithTag("api-key").getVisibility());
   Spinner model=root.findViewWithTag("model-choice");
   assertEquals(View.VISIBLE,model.getVisibility());
   assertTrue("The selector takes the full width of its card",engines.getWidth()>280);
   assertEquals(engines.getWidth(),model.getWidth());
   assertNotNull("The selector owns the border",engines.getBackground());
   assertNotNull(engines.getPopupBackground());
   assertNull("The selected item must not paint a second rectangle",engines.getSelectedView().getBackground());
   assertNull(model.getSelectedView().getBackground());
   capture(a,"deep-engine-cloud",860);
  }
 }
 @Test public void navigationAndSeparateReadAndOutputBoxesRender()throws Exception{
  reset();
  try(var c=Robolectric.buildActivity(MainActivity.class).setup()){
   Activity a=c.get();View root=a.getWindow().getDecorView();
   capture(a,"deep-reading-entry",860);
   assertTrue(named(root,"ابدأ الترجمة  ▶").getHeight()<=Ui.dp(a,70));
   while(Shadows.shadowOf(a).getNextStartedActivity()!=null){}
   View shortcut=named(root,"مناطق القراءة");
   assertNotNull(shortcut);assertTrue(((View)shortcut.getParent()).performClick());
   assertEquals(ReadingCardsActivity.class.getName(),Shadows.shadowOf(a).getNextStartedActivity().getComponent().getClassName());
  }
  Bitmap game=Bitmap.createBitmap(640,360,Bitmap.Config.ARGB_8888);
  Canvas scene=new Canvas(game);scene.drawColor(0xff182a42);
  Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);p.setColor(0xff223c54);scene.drawRect(0,202,640,290,p);
  p.setColor(0xff304d65);scene.drawRect(36,91,110,250,p);scene.drawRect(123,72,205,247,p);scene.drawRect(454,83,520,255,p);scene.drawRect(532,130,595,255,p);
  p.setColor(0xff111f35);scene.drawRect(0,290,640,360,p);
  p.setColor(Color.WHITE);p.setTextAlign(Paint.Align.CENTER);p.setTextSize(23);scene.drawText("Jason: Open the door.",320,328,p);
  PhoneVideoPreview.latest=game;
  try(var c=Robolectric.buildActivity(ReadingCardsActivity.class).setup()){
   Activity a=c.get();View root=a.getWindow().getDecorView();capture(a,"deep-reading-box",780);
   Button read=root.findViewWithTag("edit-reading-box"), out=root.findViewWithTag("edit-translation-box");
   assertTrue(read.isSelected());out.performClick();assertTrue(out.isSelected());assertFalse(read.isSelected());
   capture(a,"deep-translation-box",780);
  }finally{PhoneVideoPreview.clear();game.recycle();}
 }
 @Test public void moreAndUpdatesAreSeparateAndIdleUntilTheUserChecks()throws Exception{
  reset();
  try(var c=Robolectric.buildActivity(MoreActivity.class).setup()){
   Activity a=c.get();View root=a.getWindow().getDecorView();capture(a,"deep-more",780);
   assertNotNull(root.findViewWithTag("ReadingCardsActivity-entry"));assertTrue(root.findViewWithTag("UpdateActivity-entry").performClick());
   assertEquals(UpdateActivity.class.getName(),Shadows.shadowOf(a).getNextStartedActivity().getComponent().getClassName());
  }
  try(var c=Robolectric.buildActivity(UpdateActivity.class).setup()){
   Activity a=c.get();View root=a.getWindow().getDecorView();capture(a,"deep-updates",800);
   assertTrue(named(root,"فحص وتنزيل أحدث تحديث").isEnabled());
   assertFalse(named(root,"تثبيت الحزمة المحفوظة").isEnabled());
   assertNotNull(root.findViewWithTag("update-state"));
  }
 }
}
