// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;
import android.os.Bundle;
/** Do not OCR our own settings/credentials when external screen capture is active. */
public final class PhoneApplication extends Application {
 @Override public void onCreate(){super.onCreate();ReadingCards.adoptApprovedOnce(this);registerActivityLifecycleCallbacks(new ActivityLifecycleCallbacks(){
  private int started;private final android.os.Handler handler=new android.os.Handler(android.os.Looper.getMainLooper());private Activity foreground;private final PairingPrompt pairing=new PairingPrompt();
  private final Runnable appBackground=()->{if(started==0){Status.translatorUiVisible=false;LiveTools.background();}};
  private final Runnable pairingPoll=new Runnable(){public void run(){Activity a=foreground;if(a==null)return;pairing.check(a);handler.postDelayed(this,1000);}};
  public void onActivityResumed(Activity a){foreground=a;handler.removeCallbacks(pairingPoll);handler.post(pairingPoll);Status.translatorUiVisible=true;LiveTools.foreground(a);}
  public void onActivityPaused(Activity a){if(foreground==a){foreground=null;handler.removeCallbacks(pairingPoll);pairing.dismiss(a);}if(LiveTools.player()==null||!(a instanceof XboxActivity||a instanceof NativeVideoActivity||a.getIntent().getBooleanExtra(LiveTools.PANEL,false)))Status.translatorUiVisible=false;}
  public void onActivityCreated(Activity a,Bundle b){}public void onActivityStarted(Activity a){started++;handler.removeCallbacks(appBackground);Status.translatorUiVisible=true;}public void onActivityStopped(Activity a){started=Math.max(0,started-1);if(started==0){handler.removeCallbacks(appBackground);handler.postDelayed(appBackground,350);}}public void onActivitySaveInstanceState(Activity a,Bundle b){}public void onActivityDestroyed(Activity a){}
 });}
}
