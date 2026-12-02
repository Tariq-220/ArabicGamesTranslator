// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.app.*;
/** One approval dialog on the visible page, including a live Xbox/PS5 session. */
final class PairingPrompt {
 private AlertDialog dialog;private Activity owner;
 void check(Activity activity){
  RelayServer relay=RelayServer.active;if(relay==null||activity.isFinishing()||activity.isDestroyed())return;Status.clients=relay.clients();
  String challenge=relay.pendingChallenge();if(challenge==null||dialog!=null)return;
  owner=activity;dialog=new AlertDialog.Builder(activity).setTitle("ربط الشاشة")
   .setMessage("تأكد أن الرمز نفسه ظاهر على شاشتك: "+challenge+"\nوافق إذا طلبت الربط من الشاشة الآن.")
   .setPositiveButton("ربط شاشتي",(d,w)->relay.approve(challenge,true)).setNegativeButton("رفض",(d,w)->relay.approve(challenge,false)).create();
  dialog.setOnDismissListener(d->{dialog=null;owner=null;});dialog.show();
 }
 void dismiss(Activity activity){if(owner==activity&&dialog!=null)dialog.dismiss();}
}
