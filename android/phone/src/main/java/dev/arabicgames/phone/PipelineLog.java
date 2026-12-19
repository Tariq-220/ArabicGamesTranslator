// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.Context;import org.json.*;import java.io.*;import java.nio.charset.StandardCharsets;import java.util.*;import java.util.concurrent.*;
/** Private bounded diagnostics. No provider configuration, keys, images or network addresses. */
final class PipelineLog{
 static final int LIMIT=400;private static PipelineLog active;
 static synchronized void bind(Context context){Context c=context.getApplicationContext();File file=new File(c.getFilesDir(),"pipeline-events.json");if(active==null||!active.file.equals(file))active=new PipelineLog(file,()->c.getSharedPreferences("reading",0).getBoolean("history",true));}
 static synchronized void event(String channel,String stage,String label,String source){if(active!=null)active.record(channel,stage,label,source,"",null);}
 static synchronized void event(String channel,String stage,String label,String source,String arabic,JSONObject details){if(active!=null)active.record(channel,stage,label,source,arabic,details);}
 static synchronized JSONArray snapshot(Context c){bind(c);return active.snapshot();}
 static synchronized void clear(Context c){bind(c);active.clear();}
 static JSONObject failure(Throwable error){while(error.getCause()!=null&&(error instanceof CompletionException||error instanceof ExecutionException))error=error.getCause();JSONObject out=new JSONObject();try{String code=error instanceof AiClient.Failure?((AiClient.Failure)error).detail:"provider_failure";out.put("error_code",code.matches("[a-z0-9_]{1,80}")?code:"provider_failure");if(error instanceof AiClient.Failure)out.put("http_status",((AiClient.Failure)error).status).put("retry_ms",((AiClient.Failure)error).retryMs);}catch(JSONException ignored){}return out;}
 interface Sink{void write(File file,String text)throws IOException;}
 private final File file;private final java.util.function.BooleanSupplier enabled;private final Sink sink;
 private final ArrayList<JSONObject> events=new ArrayList<>();private long sequence,revision;private boolean scheduled;
 private final ScheduledExecutorService writer=Executors.newSingleThreadScheduledExecutor(r->{Thread t=new Thread(r,"pipeline-log-storage");t.setDaemon(true);return t;});
 PipelineLog(File file,java.util.function.BooleanSupplier enabled){this(file,enabled,(path,text)->{File tmp=new File(path.getPath()+".tmp");java.nio.file.Files.write(tmp.toPath(),text.getBytes(StandardCharsets.UTF_8));java.nio.file.Files.move(tmp.toPath(),path.toPath(),java.nio.file.StandardCopyOption.REPLACE_EXISTING);});}
 PipelineLog(File file,java.util.function.BooleanSupplier enabled,Sink sink){this.file=file;this.enabled=enabled;this.sink=sink;try{if(file.isFile()&&file.length()<3_000_000){JSONArray saved=new JSONArray(new String(java.nio.file.Files.readAllBytes(file.toPath()),StandardCharsets.UTF_8));for(int i=Math.max(0,saved.length()-LIMIT);i<saved.length();i++){JSONObject e=saved.getJSONObject(i);events.add(e);sequence=Math.max(sequence,e.optLong("event_id"));}}}catch(Exception ignored){}}
 private static String shortText(String text,int limit){return text==null?"":text.substring(0,Math.min(limit,text.length()));}
 synchronized void record(String channel,String stage,String label,String source,String arabic,JSONObject details){if(!enabled.getAsBoolean())return;long now=System.currentTimeMillis();try{
  // Collapse repeated frames for this channel without hiding changes or request failures.
  if(details==null||!details.has("ocr_reader")&&!details.has("bridge_roundtrip_ms")&&!details.has("screen_interactive"))for(int i=events.size()-1;i>=Math.max(0,events.size()-32);i--){JSONObject old=events.get(i);if(!channel.equals(old.optString("channel")))continue;if(stage.equals(old.optString("stage"))&&shortText(label,200).equals(old.optString("state"))&&shortText(source,1800).equals(old.optString("source"))&&shortText(arabic,2500).equals(old.optString("arabic"))&&now-old.optLong("last_time",old.optLong("time"))<2000){old.put("repeats",old.optInt("repeats",1)+1).put("last_time",now);changed();return;}}
  JSONObject e=new JSONObject().put("type","pipeline-event").put("event_id",++sequence).put("time",now).put("channel",shortText(channel,80)).put("stage",shortText(stage,80)).put("state",shortText(label,200)).put("source",shortText(source,1800)).put("arabic",shortText(arabic,2500)).put("repeats",1);
  if(details!=null)for(String key:new String[]{"error_code","http_status","retry_ms","read_ms","queue_ms","inference_ms","publish_wait_ms","relay_ms","total_ms","raw_lines","selected_lines","reason","width","height","capture_region","stored_region","recovery","accepted_text","ocr_reader","ocr_requested","ocr_ms","ocr_queue_ms","ocr_run_ms","ocr_prior_ms","frame_age_ms","bridge_roundtrip_ms","locked_capture","screen_interactive"})if(details.has(key))e.put(key,details.opt(key));events.add(e);while(events.size()>LIMIT)events.remove(0);changed();
 }catch(JSONException ignored){}}
 synchronized JSONArray snapshot(){try{return new JSONArray(new JSONArray(events).toString());}catch(JSONException e){return new JSONArray();}}
 synchronized void clear(){events.clear();changed();}
 private void changed(){revision++;if(scheduled)return;scheduled=true;writer.schedule(this::persist,8,TimeUnit.SECONDS);}
 private void persist(){String text;long saved;synchronized(this){text=new JSONArray(events).toString();saved=revision;}try{sink.write(file,text);}catch(IOException ignored){}synchronized(this){scheduled=false;if(saved!=revision)changed();}}
 static synchronized void checkpoint(){if(active!=null)active.writer.execute(active::persist);}
 void flush()throws Exception{writer.submit(this::persist).get(5,TimeUnit.SECONDS);}
}
