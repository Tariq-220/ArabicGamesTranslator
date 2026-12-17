// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;import android.content.Context;
final class ReadingOptions {
 static final String[] MODES={"subtitles","all","left","right","phoneRight","phoneLeft"};
 static void select(Context c,int which){if(which<0||which>=MODES.length)throw new IllegalArgumentException();c.getSharedPreferences("reading",0).edit().putString("region",MODES[which]).putBoolean("dialogueOnly",which==0).apply();CaptureService.readingChanged();Status.message="تغيّرت منطقة القراءة؛ الترجمة في شريط النص. ارجع للحوار بعد إغلاق الرسائل أو القوائم.";}
 static boolean showCaptions(Context c){return c.getSharedPreferences("reading",0).getBoolean("showCaptions",true);}
 static boolean translationEnabled(Context c){return c.getSharedPreferences("reading",0).getBoolean("liveTranslation",true);}
 static boolean keepXboxAtLock(Context c){return c.getSharedPreferences("reading",0).getBoolean("screenOffXbox",true);}
 static int areaMs(Context c,int fallback){int v=c.getSharedPreferences("reading",0).getInt("areaReadMs",-1);return v<16?fallback:Math.max(16,Math.min(2000,v));}
 static boolean onlyDialogue(Context c){return c.getSharedPreferences("reading",0).getBoolean("onlyDialogueCards",false);}
 private static volatile long thermalCheckAt;
 private static volatile int thermal;
 static int thermalStatus(Context c){
  if(android.os.Build.VERSION.SDK_INT<29)return 0;
  long now=android.os.SystemClock.elapsedRealtime();
  if(now>=thermalCheckAt){
   android.os.PowerManager power=c.getSystemService(android.os.PowerManager.class);
   thermal=power==null?0:power.getCurrentThermalStatus();
   thermalCheckAt=now+4000;
  }
  return thermal;
 }
 static int frameMs(Context c){
  String provider=AiPreferences.provider(c);
  int delay=AiPreferences.NATIVE.equals(provider)||AiPreferences.LOCAL.equals(provider)?LocalTiming.interval(c):captureMs(c);
  int temperature=thermalStatus(c);
  if(temperature>=android.os.PowerManager.THERMAL_STATUS_SEVERE)return Math.max(delay,180);
  if(temperature>=android.os.PowerManager.THERMAL_STATUS_MODERATE)return Math.max(delay,105);
  return delay;
 }
 static int captureMs(Context c){int fps=Math.max(1,Math.min(60,c.getSharedPreferences("reading",0).getInt("captureFps",12)));int ms=Math.max(16,1000/fps);return c.getSharedPreferences("reading",0).getBoolean("fastMode",false)?Math.min(ms,onlyDialogue(c)?50:80):ms;}
 static int settleMs(Context c){int ms=Math.max(0,Math.min(1000,c.getSharedPreferences("reading",0).getInt("settleMs",120)));return c.getSharedPreferences("reading",0).getBoolean("fastMode",false)?Math.min(ms,30):ms;}
 static int goneMs(Context c){return Math.max(50,Math.min(5000,c.getSharedPreferences("reading",0).getInt("goneMs",800)));}
 static void show(Activity a){LiveTools.open(a,ReadingCardsActivity.class);}
}
