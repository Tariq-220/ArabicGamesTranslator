// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.Activity;import android.content.Intent;import android.view.*;
/** Tools share the visible player's task; the bottom sheet leaves its picture live. */
final class LiveTools {
 private static java.lang.ref.WeakReference<XboxActivity> xbox=new java.lang.ref.WeakReference<>(null);
 private static java.lang.ref.WeakReference<NativeVideoActivity> ps5=new java.lang.ref.WeakReference<>(null);
 static void attach(XboxActivity a){xbox=new java.lang.ref.WeakReference<>(a);}
 static void attach(NativeVideoActivity a){ps5=new java.lang.ref.WeakReference<>(a);}
 static void detach(XboxActivity a){if(xbox.get()==a)xbox.clear();}
 static void detach(NativeVideoActivity a){if(ps5.get()==a)ps5.clear();}
 static Activity player(){Activity a=xbox.get();if(a==null||a.isFinishing()||a.isDestroyed())a=ps5.get();return a==null||a.isFinishing()||a.isDestroyed()?null:a;}
 static boolean returnToPlayer(Activity source){Activity a=player();if(a==null)return false;if(a!=source)source.startActivity(new Intent(source,a.getClass()).addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT));return true;}
 static void foreground(Activity a){XboxActivity p=xbox.get();if(p!=null&&a.getIntent().getBooleanExtra(PANEL,false))p.resumeFromTools();}
 static void background(){XboxActivity p=xbox.get();if(p!=null)p.pauseForBackground();}
 static final String PANEL="live-tools-panel";static final int REQUEST=909;
 static void open(Activity source,Class<? extends Activity> target){
  Activity active=player();if(source==active&&source instanceof XboxActivity)((XboxActivity)source).prepareTools();
  if(source==active&&source instanceof NativeVideoActivity)((NativeVideoActivity)source).prepareTools();
  Intent intent=new Intent(source,target).addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT);if((active!=null||source.getIntent().getBooleanExtra(PANEL,false))&&target!=SourcePathsActivity.class&&target!=SecondScreenActivity.class)intent.putExtra(PANEL,true);
  source.startActivityForResult(intent,REQUEST);
 }
 static void navigate(Activity source,Class<? extends Activity> target){
  if(source.getClass()==target)return;
  if(target==ReadingCardsActivity.class&&player() instanceof XboxActivity xbox){
   if(source==xbox)xbox.editCards();
   else source.startActivity(new Intent(source,XboxActivity.class)
    .addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT).putExtra(XboxActivity.EDIT_CARDS,true));
   return;
  }
  if(player()!=null||source.getIntent().getBooleanExtra(PANEL,false))open(source,target);
  else source.startActivity(new Intent(source,target).addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT));
 }
 static void theme(Activity a){a.setTheme(android.R.style.Theme_Material_NoActionBar);}
}
