// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

/** Converts live evidence into separate, actionable status indicators. */
final class SessionHealth {
 enum Tone { READY, WAITING, ERROR, IDLE }
 record Signal(String label, Tone tone) {}
 record Snapshot(Signal source, Signal engine, Signal display, Signal translation) {}

 static Snapshot resolve(boolean externalPc, boolean receiving, boolean engineConfigured,
   boolean engineReady, boolean localDisplay, int clients, boolean translationEnabled,
   boolean readingActive, boolean sourceError, boolean engineError) {
  if (externalPc) return new Snapshot(
    new Signal("من الكمبيوتر", Tone.IDLE), new Signal("على ويندوز", Tone.IDLE),
    new Signal("تحقّق من ويندوز", Tone.IDLE), new Signal("جلسة خارجية", Tone.IDLE));
  Signal source=sourceError?new Signal("خطأ بالبث",Tone.ERROR):
    receiving?new Signal("يصل الفيديو",Tone.READY):new Signal("ينتظر الصورة",Tone.WAITING);
  Signal engine=engineError?new Signal("خطأ بالمحرك",Tone.ERROR):
    engineReady?new Signal("جاهز",Tone.READY):
    engineConfigured?new Signal("لم يُختبر",Tone.IDLE):new Signal("يحتاج إعداد",Tone.WAITING);
  Signal display=localDisplay?new Signal("على الجوال",Tone.READY):
    clients>0?new Signal("متصلة",Tone.READY):new Signal("غير متصلة",Tone.WAITING);
  Signal translation=!translationEnabled?new Signal("متوقفة",Tone.IDLE):
    sourceError||engineError?new Signal("تحتاج متابعة",Tone.ERROR):
    readingActive&&receiving&&engineReady?new Signal("القراءة تعمل",Tone.READY):
    readingActive?new Signal("قيد التجهيز",Tone.WAITING):new Signal("لم تبدأ",Tone.IDLE);
  return new Snapshot(source,engine,display,translation);
 }
 private SessionHealth(){}
}
