// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import org.junit.Test;
import static org.junit.Assert.*;

public class SessionHealthTest {
 @Test public void disconnectedScreenDoesNotImplyTheReaderStopped(){
  var state=SessionHealth.resolve(false,true,true,true,false,0,true,true,false,false);
  assertEquals(SessionHealth.Tone.READY,state.source().tone());
  assertEquals(SessionHealth.Tone.READY,state.translation().tone());
  assertEquals(SessionHealth.Tone.WAITING,state.display().tone());
 }
 @Test public void localOutputDoesNotNeedAReceiver(){
  var state=SessionHealth.resolve(false,true,true,true,true,0,true,true,false,false);
  assertEquals("على الجوال",state.display().label());
  assertEquals(SessionHealth.Tone.READY,state.display().tone());
 }
 @Test public void configurationAloneDoesNotClaimLiveTranslation(){
  var state=SessionHealth.resolve(false,false,true,false,false,0,true,false,false,false);
  assertEquals("لم يُختبر",state.engine().label());
  assertEquals(SessionHealth.Tone.IDLE,state.translation().tone());
 }
 @Test public void errorsAndAnExplicitStopAreSeparate(){
  var problem=SessionHealth.resolve(false,true,true,true,false,1,true,true,false,true);
  assertEquals(SessionHealth.Tone.ERROR,problem.engine().tone());
  assertEquals(SessionHealth.Tone.ERROR,problem.translation().tone());
  assertEquals(SessionHealth.Tone.READY,problem.display().tone());
  var stopped=SessionHealth.resolve(false,true,true,true,false,1,false,true,true,true);
  assertEquals("متوقفة",stopped.translation().label());
  assertEquals(SessionHealth.Tone.ERROR,stopped.source().tone());
 }
 @Test public void externalPcIsNotReportedAsBrokenOrConnectedWithoutEvidence(){
  var pc=SessionHealth.resolve(true,false,false,false,false,0,true,false,true,true);
  assertEquals(SessionHealth.Tone.IDLE,pc.source().tone());
  assertEquals(SessionHealth.Tone.IDLE,pc.engine().tone());
  assertEquals(SessionHealth.Tone.IDLE,pc.display().tone());
 }
}
