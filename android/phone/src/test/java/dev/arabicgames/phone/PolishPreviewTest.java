// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.view.View;
import android.view.ViewGroup;
import android.widget.TextView;
import java.nio.file.Files;
import java.nio.file.Path;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.annotation.Config;
import org.robolectric.annotation.GraphicsMode;

import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35,qualifiers="w360dp-h780dp-port")
@GraphicsMode(GraphicsMode.Mode.NATIVE)
public class PolishPreviewTest {
 private void snapshot(Activity a,String label) throws Exception{
  View root=a.getWindow().getDecorView();
  root.measure(View.MeasureSpec.makeMeasureSpec(360,View.MeasureSpec.EXACTLY),
   View.MeasureSpec.makeMeasureSpec(780,View.MeasureSpec.EXACTLY));
  root.layout(0,0,360,780);
  Bitmap image=Bitmap.createBitmap(360,780,Bitmap.Config.ARGB_8888);
  try{
   root.draw(new Canvas(image));
   Path folder=Path.of("build","ui-previews");Files.createDirectories(folder);
   try(var out=Files.newOutputStream(folder.resolve(label+".png"))){assertTrue(image.compress(Bitmap.CompressFormat.PNG,100,out));}
  }finally{image.recycle();}
 }

 @Test public void phoneHomeKeepsGameSelectorAndStatusOnTheSameSurface()throws Exception{
  try(var c=Robolectric.buildActivity(MainActivity.class).setup()){
   Activity a=c.get();
   ViewGroup panel=a.findViewById(android.R.id.content).findViewWithTag("home-session-controls");
   assertNotNull(panel);
   TextView game=panel.findViewWithTag("game-profile");
   assertEquals("GTA VI  ▾",game.getText().toString());
   assertNotNull(panel.findViewWithTag("session-status"));
   snapshot(a,"polish-home");
  }
 }
 @Test public void menuTabsAttachTheSameNavigationAndRender()throws Exception{
  try(var c=Robolectric.buildActivity(SourcePathsActivity.class).setup()){Activity a=c.get();snapshot(a,"polish-source");assertNotNull(a.findViewById(android.R.id.content).findViewWithTag("shared-bottom-nav"));}
  try(var c=Robolectric.buildActivity(AiSettingsActivity.class).setup()){Activity a=c.get();snapshot(a,"polish-engine");assertNotNull(a.findViewById(android.R.id.content).findViewWithTag("shared-bottom-nav"));}
  try(var c=Robolectric.buildActivity(SecondScreenActivity.class).setup()){Activity a=c.get();snapshot(a,"polish-display");assertNotNull(a.findViewById(android.R.id.content).findViewWithTag("shared-bottom-nav"));}
  try(var c=Robolectric.buildActivity(MoreActivity.class).setup()){Activity a=c.get();snapshot(a,"polish-more");assertNotNull(a.findViewById(android.R.id.content).findViewWithTag("shared-bottom-nav"));}
 }
}
