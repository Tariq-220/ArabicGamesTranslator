// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.tv;
import android.app.AlertDialog;
import android.content.*;
import android.os.Looper;
import android.view.*;
import android.widget.*;
import java.lang.reflect.*;
import java.time.Duration;
import java.util.concurrent.atomic.AtomicBoolean;
import org.junit.*;
import org.junit.runner.RunWith;
import org.robolectric.*;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowAlertDialog;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35,qualifiers="w960dp-h540dp-land-television")
public final class TvSecureLanModeTest {
 private static SharedPreferences prefs(){return RuntimeEnvironment.getApplication().getSharedPreferences("MainActivity",Context.MODE_PRIVATE);}
 @Before public void reset(){prefs().edit().clear().commit();}
 private static Object field(MainActivity a,String name)throws Exception{
   Field f=MainActivity.class.getDeclaredField(name);f.setAccessible(true);return f.get(a);
 }
 private static boolean legacy(MainActivity a)throws Exception{
   Method m=MainActivity.class.getDeclaredMethod("legacyConsentActive");m.setAccessible(true);return (Boolean)m.invoke(a);
 }
 @Test public void rememberedSecureModeDoesNotOpenLegacyConnectionAndRepairOpensSecureDialog()throws Exception{
  prefs().edit().putBoolean("secureLanV2",true).putString("secureLanPublicHost","192.168.1.20")
      .putString("secureLanPublicPin","a".repeat(64)).putString("host","192.168.1.21").putString("code","12345678").commit();
  try(var c=Robolectric.buildActivity(MainActivity.class).setup()){
   MainActivity a=c.get();assertEquals(true,field(a,"secureMode"));assertFalse(legacy(a));assertNull(field(a,"connection"));assertNull(field(a,"pollTask"));
   assertEquals("192.168.1.21",a.getPreferences(0).getString("host",""));
   Method repair=MainActivity.class.getDeclaredMethod("repairConnection");repair.setAccessible(true);repair.invoke(a);
   AlertDialog dialog=ShadowAlertDialog.getLatestAlertDialog();assertNotNull(dialog);
   assertTrue((dialog.getWindow().getAttributes().flags&WindowManager.LayoutParams.FLAG_SECURE)!=0);
   dialog.getButton(AlertDialog.BUTTON_NEGATIVE).performClick();
   assertEquals(true,field(a,"secureMode"));assertFalse(legacy(a));assertNull(field(a,"connection"));assertNull(field(a,"secureClient"));
  }
 }
 @Test public void legacyConsentIsExplicitTemporaryAndNeverPersisted()throws Exception{
  try(var c=Robolectric.buildActivity(MainActivity.class).setup()){
   MainActivity a=c.get();assertFalse(legacy(a));assertNull(field(a,"connection"));
   AtomicBoolean accepted=new AtomicBoolean();Method confirm=MainActivity.class.getDeclaredMethod("confirmLegacy",Runnable.class);confirm.setAccessible(true);
   confirm.invoke(a,(Runnable)()->accepted.set(true));
   AlertDialog dialog=ShadowAlertDialog.getLatestAlertDialog();assertNotNull(dialog);dialog.getButton(AlertDialog.BUTTON_NEGATIVE).performClick();Shadows.shadowOf(Looper.getMainLooper()).idle();
   assertFalse(accepted.get());assertFalse(legacy(a));
   confirm.invoke(a,(Runnable)()->accepted.set(true));dialog=ShadowAlertDialog.getLatestAlertDialog();
   dialog.getButton(AlertDialog.BUTTON_POSITIVE).performClick();Shadows.shadowOf(Looper.getMainLooper()).idle();
   assertTrue(accepted.get());assertTrue(legacy(a));assertEquals(false,a.getPreferences(0).getBoolean("secureLanV2",true));
   Shadows.shadowOf(Looper.getMainLooper()).idleFor(Duration.ofMinutes(31));
   assertFalse(legacy(a));assertNull(field(a,"connection"));assertNull(field(a,"pollTask"));
  }
 }
}
