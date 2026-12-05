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
  Intent intent=new Intent(source,target);if(active!=null||source.getIntent().getBooleanExtra(PANEL,false))intent.putExtra(PANEL,true);
  source.startActivityForResult(intent,REQUEST);
 }
 static void navigate(Activity source,Class<? extends Activity> target){if(player()!=null||source.getIntent().getBooleanExtra(PANEL,false))open(source,target);else source.startActivity(new Intent(source,target));}
 static void theme(Activity a){a.setTheme(a.getIntent().getBooleanExtra(PANEL,false)&&!(a instanceof ReadingCardsActivity)?dev.arabicgames.phone.R.style.LiveToolsPanel:android.R.style.Theme_Material_NoActionBar);}
 static void size(Activity a){if(a instanceof ReadingCardsActivity)return;if(!a.getIntent().getBooleanExtra(PANEL,false))return;BottomNavigation.attach(a);android.util.DisplayMetrics m=a.getResources().getDisplayMetrics();int top=(int)(m.heightPixels*.38);Activity p=player();if(p!=null){View preview=p.findViewById(android.R.id.content).findViewWithTag("live-player");if(preview!=null&&preview.getHeight()>0){int[] point=new int[2];preview.getLocationOnScreen(point);top=point[1]+preview.getHeight();View bar=p.findViewById(android.R.id.content).findViewWithTag("session-status");if(bar!=null&&bar.getHeight()>0){bar.getLocationOnScreen(point);top=Math.max(top,point[1]+bar.getHeight());}}}
  int height=Math.max((int)(m.heightPixels*.35),Math.min((int)(m.heightPixels*.70),m.heightPixels-top));a.getWindow().clearFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);if(a instanceof ReadingCardsActivity)a.getWindow().addFlags(WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL);a.getWindow().setLayout(WindowManager.LayoutParams.MATCH_PARENT,height);a.getWindow().setGravity(Gravity.BOTTOM);
 }
}
