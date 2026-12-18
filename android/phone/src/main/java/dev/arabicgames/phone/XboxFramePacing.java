// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

/** Align the Xbox request tick with when the native reader can actually accept an image. */
final class XboxFramePacing {
 private XboxFramePacing(){}
 static long admissionWait(long now,long lastOcr,int interval,boolean busy){
  long remaining=Math.max(0,interval-(now-lastOcr));
  // When the recognizer is still running there is no precise deadline. Do not spin.
  return busy?Math.max(50,remaining):remaining;
 }
 static long nextPoll(int interval,long captureWait,long admissionWait){
  // An early tick is not a missed frame: retry at the remaining native deadline rather
  // than losing an entire display tick. Keep the configured/thermal request interval.
  long wait=admissionWait>0?Math.min(interval,Math.max(8,admissionWait)):interval;
  return Math.max(captureWait,wait);
 }
}
