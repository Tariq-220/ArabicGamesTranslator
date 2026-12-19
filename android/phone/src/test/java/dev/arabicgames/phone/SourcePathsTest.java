// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;
import android.content.Intent;
import android.view.*;
import android.widget.*;
import org.junit.*;
import org.junit.runner.RunWith;
import org.robolectric.*;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;
@RunWith(RobolectricTestRunner.class) @Config(sdk=35)
public class SourcePathsTest {
 private static Button button(View view,String label){
  if(view instanceof Button && ((Button)view).getText().toString().equals(label))return (Button)view;
  if(view instanceof ViewGroup)for(int i=0;i<((ViewGroup)view).getChildCount();i++){
   Button found=button(((ViewGroup)view).getChildAt(i),label);if(found!=null)return found;
  }return null;
 }
 private static View item(View view,String description){
  if(view.getContentDescription()!=null&&description.contentEquals(view.getContentDescription()))return view;
  if(view instanceof ViewGroup group)for(int i=0;i<group.getChildCount();i++){
   View found=item(group.getChildAt(i),description);if(found!=null)return found;
  }
  return null;
 }
 @Test public void mainRoutesToAlternativeSources(){
  try(var controller=Robolectric.buildActivity(MainActivity.class,new Intent().putExtra("advanced-tools",true)).setup()){
   MainActivity a=controller.get();button(a.getWindow().getDecorView(),"PS5 / الكمبيوتر / OBS — طرق أخرى").performClick();
   Intent next=Shadows.shadowOf(a).getNextStartedActivity();assertEquals(SourcePathsActivity.class.getName(),next.getComponent().getClassName());
  }
 }
 @Test public void onlyTheSelectedSourceShowsItsSetupAction(){
  try(var controller=Robolectric.buildActivity(SourcePathsActivity.class).setup()){
   SourcePathsActivity activity=controller.get();
   View root=activity.getWindow().getDecorView();
   assertNull(button(root,"ربط PlayStation 5"));
   View ps5=item(root,"PlayStation 5، الربط المباشر مع الجهاز");
   assertNotNull(ps5);ps5.performClick();
   Button pair=button(root,"ربط PlayStation 5");assertNotNull(pair);
   Button help=button(root,"خطوات الإعداد لأول مرة");assertNotNull(help);
   ViewGroup group=(ViewGroup)help.getParent();View instructions=group.getChildAt(group.indexOfChild(help)+1);
   assertEquals(View.GONE,instructions.getVisibility());help.performClick();assertEquals(View.VISIBLE,instructions.getVisibility());
   assertNull(button(root,"فتح Xbox"));pair.performClick();
   Intent next=Shadows.shadowOf(activity).getNextStartedActivity();
   assertEquals(NativePlayStationActivity.class.getName(),next.getComponent().getClassName());
  }
 }
}
