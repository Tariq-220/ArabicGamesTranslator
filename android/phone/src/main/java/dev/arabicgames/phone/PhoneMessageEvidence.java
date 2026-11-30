// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.RectF;
import java.util.*;
/** Geometry and separate messages can confirm dim phone pages; wallpaper brightness cannot veto them. */
final class PhoneMessageEvidence {
 static PhoneAreas.Row contact(List<PhoneAreas.Row> rows){for(PhoneAreas.Row r:rows.subList(0,Math.min(6,rows.size())))if(!r.source.contains(":")&&CaptionPolicy.name(r.source)!=null)return r;return null;}
 static boolean coherent(List<PhoneAreas.Row> rows,int width,int height){
  PhoneAreas.Row header=contact(rows);if(header==null)return false;float center=header.box.centerX();double radius=Math.max(.16,Math.min(.43,header.box.height()*height/Math.max(1.,width)*11));
  List<PhoneAreas.Row> body=new ArrayList<>();for(PhoneAreas.Row r:rows)if(r!=header&&r.box.top>header.box.bottom&&Math.abs(r.box.centerX()-center)<radius&&!PhoneAreas.dialogue(r.source)&&CaptionPolicy.body(r.source))body.add(r);
  if(body.size()<3)return false;int groups=0;float bottom=0,lastHeight=0;RectF bounds=new RectF(header.box);
  for(PhoneAreas.Row r:body){if(groups==0||r.box.top-bottom>Math.max(lastHeight,r.box.height())*.65)groups++;bottom=r.box.bottom;lastHeight=r.box.height();bounds.union(r.box);}
  return groups>=3&&bounds.height()*height>=bounds.width()*width*1.05;
 }
 static RectF layout(List<PhoneAreas.Row> rows){PhoneAreas.Row header=contact(rows);if(header==null)return null;RectF box=new RectF(header.box);for(PhoneAreas.Row r:rows)box.union(r.box);if(header.box.top<.22&&box.width()>=.6)return null;box.inset(-.025f,-.025f);box.intersect(0,0,1,1);return box;}
}
