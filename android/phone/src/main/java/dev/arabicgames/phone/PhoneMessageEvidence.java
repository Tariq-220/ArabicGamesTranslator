// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.graphics.RectF;
import java.util.*;
/** Geometry and separate messages can confirm dim phone pages; wallpaper brightness cannot veto them. */
final class PhoneMessageEvidence {
 static boolean clipped(List<RectF> rows){
  if(rows.isEmpty())return false;
  long left=rows.stream().filter(row->row.left<=.027f).count();
  long right=rows.stream().filter(row->row.right>=.973f).count();
  return Math.max(left,right)*2>=rows.size();
 }
 static PhoneAreas.Row contact(List<PhoneAreas.Row> rows){for(PhoneAreas.Row r:rows.subList(0,Math.min(6,rows.size())))if(!r.source.contains(":")&&CaptionPolicy.name(r.source)!=null)return r;return null;}
 static boolean inbox(List<PhoneAreas.Row> rows){
  boolean suggested=rows.stream().anyMatch(row->row.source.trim().equalsIgnoreCase("Suggested"));
  boolean messages=rows.stream().anyMatch(row->row.source.trim().equalsIgnoreCase("Messages"));
  return suggested&&messages || (suggested||messages)&&rows.stream()
      .filter(row->CaptionPolicy.name(row.source)!=null).count()>=2;
 }
 static PhoneAreas.Row threadHeader(List<PhoneAreas.Row> rows){
  if(rows.isEmpty()||inbox(rows))return null;
  PhoneAreas.Row first=rows.get(0);
  if(first.box.top>.40f||first.box.height()>.11f||!CaptionPolicy.surface(first.background)
      ||!CaptionPolicy.heading(first.source)||CaptionPolicy.body(first.source))return null;
  if(CaptionPolicy.name(first.source)!=null)return first;
  boolean paragraph=rows.stream().filter(row->row.box.top>=first.box.bottom&&CaptionPolicy.surface(row.background))
      .filter(row->CaptionPolicy.body(row.source)).limit(2).count()==2;
  return paragraph&&first.box.width()<.42f?first:null;
 }
 static boolean coherent(List<PhoneAreas.Row> rows,int width,int height){
  PhoneAreas.Row header=contact(rows);if(header==null)return false;float center=header.box.centerX();double radius=Math.max(.16,Math.min(.43,header.box.height()*height/Math.max(1.,width)*11));
  List<PhoneAreas.Row> body=new ArrayList<>();for(PhoneAreas.Row r:rows)if(r!=header&&r.box.top>header.box.bottom&&Math.abs(r.box.centerX()-center)<radius&&!PhoneAreas.dialogue(r.source)&&CaptionPolicy.body(r.source))body.add(r);
  if(body.size()<3)return false;int groups=0;float bottom=0,lastHeight=0;RectF bounds=new RectF(header.box);
  for(PhoneAreas.Row r:body){if(groups==0||r.box.top-bottom>Math.max(lastHeight,r.box.height())*.65)groups++;bottom=r.box.bottom;lastHeight=r.box.height();bounds.union(r.box);}
  return groups>=3&&bounds.height()*height>=bounds.width()*width*1.05;
 }
 static boolean notification(List<PhoneAreas.Row> rows){
  if(rows.isEmpty()||rows.size()>16)return false;List<PhoneAreas.Row> sorted=new ArrayList<>(rows);sorted.sort(Comparator.comparingDouble(r->r.box.top));PhoneAreas.Row first=sorted.get(0);String title=first.source.trim();if(sorted.size()==1)return title.matches("(?i)(?:Map updated|Mission passed|Transaction complete)[.!]?")&&CaptionPolicy.surface(first.background);
  if(MapCardPolicy.missionHeading(title)||!CaptionPolicy.heading(title)
      ||title.matches("(?i)(?:Hey|Hi|Hello|Okay|OK|Yes|No|Wait|Done|Thanks|Sorry|New messages?|Story|Optional)"))return false;
  if(!CaptionPolicy.surface(first.background))return false;
  List<PhoneAreas.Row> body=sorted.stream().skip(1).filter(r->CaptionPolicy.surface(r.background)
      &&CaptionPolicy.body(r.source)&&r.source.split("\\s+").length>=3).collect(java.util.stream.Collectors.toList());
  if(body.isEmpty())return false;
  PhoneAreas.Row line=body.get(0);
  if(line.box.top-first.box.bottom>Math.max(first.box.height(),line.box.height())*5.5f)return false;
  return CaptionPolicy.name(title)!=null||body.size()>=2&&sorted.size()<=5;
 }
 static RectF layout(List<PhoneAreas.Row> rows){PhoneAreas.Row header=contact(rows);if(header==null)return null;RectF box=new RectF(header.box);for(PhoneAreas.Row r:rows)box.union(r.box);if(header.box.top<.22&&box.width()>=.6)return null;box.inset(-.025f,-.025f);box.intersect(0,0,1,1);return box;}
}
