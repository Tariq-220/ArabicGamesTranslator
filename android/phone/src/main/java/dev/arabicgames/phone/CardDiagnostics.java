// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import java.util.concurrent.ConcurrentHashMap;
final class CardDiagnostics {
 static final class Entry{int reads,lines;long ms;String reader="",stage="بانتظار القراءة";}
 private static final ConcurrentHashMap<String,Entry> entries=new ConcurrentHashMap<>();
 static synchronized void read(String id,int lines){Entry e=entries.computeIfAbsent(id,k->new Entry());e.reads++;e.lines=lines;e.stage=lines==0?"لم يقرأ نصًا":"تمت القراءة";PipelineLog.event(id,"ocr_count",e.stage+" · "+lines+" أسطر","");}
 static synchronized void reader(String id,String name,long ms){
  Entry e=entries.computeIfAbsent(id,k->new Entry());e.reader=name;e.ms=ms;
 }
 static synchronized void state(String id,String value){entries.computeIfAbsent(id,k->new Entry()).stage=value;PipelineLog.event(id,"card_state",value,"");}
 static synchronized String summary(String id){Entry e=entries.get(id);return e==null?"بانتظار القراءة":"قراءات: "+e.reads+" · آخر نص: "+e.lines+" أسطر · "+e.stage+(e.reader.isEmpty()?"":" · "+e.reader+" · "+e.ms+" ms");}
 static void reset(){entries.clear();}
}
