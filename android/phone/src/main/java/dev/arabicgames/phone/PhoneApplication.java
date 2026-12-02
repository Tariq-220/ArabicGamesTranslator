// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;
import android.os.Bundle;
/** Do not OCR our own settings/credentials when external screen capture is active. */
public final class PhoneApplication extends Application {
 @Override public void onCreate(){super.onCreate();registerActivityLifecycleCallbacks(new ActivityLifecycleCallbacks(){
  private int started;
  public void onActivityResumed(Activity a){Status.translatorUiVisible=true;LiveTools.size(a);LiveTools.foreground(a);}
  public void onActivityPaused(Activity a){}
  public void onActivityCreated(Activity a,Bundle b){LiveTools.size(a);}public void onActivityStarted(Activity a){started++;Status.translatorUiVisible=true;}public void onActivityStopped(Activity a){started=Math.max(0,started-1);if(started==0){Status.translatorUiVisible=false;LiveTools.background();}}public void onActivitySaveInstanceState(Activity a,Bundle b){}public void onActivityDestroyed(Activity a){}
 });}
}
