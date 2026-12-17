// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.content.Context;
import android.hardware.Sensor;
import android.hardware.SensorEvent;
import android.hardware.SensorEventListener;
import android.hardware.SensorManager;
import android.os.PowerManager;

final class ProximityDisplay implements SensorEventListener {
 private final PowerManager power;
 private final SensorManager sensors;
 private final Sensor sensor;
 private final Runnable changed;
 private PowerManager.WakeLock lock;
 private boolean covered;

 ProximityDisplay(Context context,Runnable changed){
  power=context.getSystemService(PowerManager.class);
  sensors=context.getSystemService(SensorManager.class);
  sensor=sensors==null?null:sensors.getDefaultSensor(Sensor.TYPE_PROXIMITY);
  this.changed=changed;
 }
 boolean supported(){return sensor!=null&&power!=null&&power.isWakeLockLevelSupported(PowerManager.PROXIMITY_SCREEN_OFF_WAKE_LOCK);}
 boolean active(){return lock!=null&&lock.isHeld();}
 boolean covered(){return covered&&active();}
 boolean start(){
  if(!supported())return false;
  if(active())return true;
  try{
   lock=power.newWakeLock(PowerManager.PROXIMITY_SCREEN_OFF_WAKE_LOCK,"ArabicGames:ProximityDisplay");
   lock.setReferenceCounted(false);
   lock.acquire();
   sensors.registerListener(this,sensor,SensorManager.SENSOR_DELAY_NORMAL);
   return true;
  }catch(RuntimeException error){stop();return false;}
 }
 @Override public void onSensorChanged(SensorEvent event){
  if(!active()||event.values.length==0)return;
  boolean near=event.values[0]<Math.min(5f,sensor.getMaximumRange());
  if(near==covered)return;
  covered=near;
  if(!near){
   // Re-arm the display policy for the next cover event, keeping the sensor listener registered.
   lock.release();
   lock.acquire();
  }
  changed.run();
 }
 @Override public void onAccuracyChanged(Sensor sensor,int accuracy){}
 void stop(){
  if(lock==null)return;
  sensors.unregisterListener(this);
  if(lock.isHeld())lock.release();
  lock=null;
  covered=false;
 }
}
