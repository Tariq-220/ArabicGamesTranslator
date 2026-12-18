// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import android.content.Context;
import org.json.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.*;

/** Bounded private history; no frame, account data or API credentials. */
final class DialogueStore {
 private static volatile DialogueStore instance;
 static synchronized DialogueStore get(Context c){
  if(instance==null){
   DialogueStore loaded=new DialogueStore(new File(c.getFilesDir(),"dialogue-history.json"));
   loaded.loadBundledMemory(c,"dex-community-memory.jsonl",false);
   loaded.loadBundledMemory(c,"dex-private-memory.jsonl",true);
   instance=loaded;
  }
  return instance;
 }
 private void loadBundledMemory(Context context,String asset,boolean personal){
  try(InputStream input=context.getAssets().open(asset)){
   loadBundledMemory(context,input,personal);
  }catch(FileNotFoundException ignored){
   // This distribution has no matching memory asset.
  }catch(IOException error){
   android.util.Log.w("DialogueStore","Bundled memory import will retry next launch.");
  }
 }
 void loadPrivateMemory(Context context,InputStream input)throws IOException{
  loadBundledMemory(context,input,true);
 }
 private void loadBundledMemory(Context context,InputStream input,boolean personal)throws IOException{
  try{
   var buffer=new ByteArrayOutputStream();
   byte[] chunk=new byte[8192];
   for(int length;(length=input.read(chunk))!=-1;){
    if(buffer.size()+length>4_000_000)return;
    buffer.write(chunk,0,length);
   }
   if(buffer.size()==0)return;
   byte[] bytes=buffer.toByteArray();
   byte[] digest=java.security.MessageDigest.getInstance("SHA-256").digest(bytes);
   String hash=android.util.Base64.encodeToString(digest,android.util.Base64.NO_WRAP);
   var preferences=AiPreferences.prefs(context);
   String marker=personal?"privateMemoryHash":"communityMemoryHash";
   if(hash.equals(preferences.getString(marker,"")))return;
   try(var reader=new BufferedReader(new InputStreamReader(new ByteArrayInputStream(bytes),StandardCharsets.UTF_8))){
    importComparisonHistory(reader);
   }
   if(personal){
    context.getSharedPreferences("reading",0).edit().putBoolean("history",true).apply();
    preferences.edit().putBoolean("preferSaved",true).putBoolean("reviewedOnly",false).apply();
   }
   memory.persist(()->preferences.edit().putString(marker,hash).apply());
  }catch(java.security.NoSuchAlgorithmException impossible){
   throw new IOException("Unable to hash bundled memory",impossible);
  }
 }
 interface Sink{void write(File file,String json)throws IOException;}
 private final Sink sink;
 private final File file;private final DialogueSessionArchive archives;private final ReviewedPairs persistentReviewed;private final DialogueMemory memory;private final ArrayList<JSONObject> lines=new ArrayList<>();
 private final ExecutorService writer=Executors.newSingleThreadExecutor(r->{Thread t=new Thread(r,"dialogue-storage");t.setDaemon(true);return t;});
 private long revision,nextId;private boolean writing;
 DialogueStore(File file){this(file,(target,json)->{File temp=new File(target.getPath()+".tmp");java.nio.file.Files.write(temp.toPath(),json.getBytes(StandardCharsets.UTF_8));java.nio.file.Files.move(temp.toPath(),target.toPath(),java.nio.file.StandardCopyOption.REPLACE_EXISTING);});}
 DialogueStore(File file,Sink sink){this.sink=sink;this.file=file;this.archives=new DialogueSessionArchive(new File(file.getPath()+".sessions"));this.memory=new DialogueMemory(new File(file.getPath()+".memory.jsonl"),writer);this.persistentReviewed=new ReviewedPairs(new File(file.getPath()+".reviewed.json"));try{if(file.exists()&&file.length()<4_000_000){JSONArray stored=new JSONArray(new String(java.nio.file.Files.readAllBytes(file.toPath()),StandardCharsets.UTF_8));for(int i=Math.max(0,stored.length()-200);i<stored.length();i++){JSONObject entry=stored.getJSONObject(i);lines.add(entry);nextId=Math.max(nextId,entry.optLong("id"));}}}catch(Exception ignored){lines.clear();}
  for(JSONObject entry:lines){
   if(entry.optBoolean("reported")||entry.optInt("rating")<0){forget(entry);continue;}
   if(entry.optBoolean("reviewed"))continue;
   String source=entry.optString("source"),arabic=entry.optString("arabic");
   remember(entry.optString("game"),source,arabic,entry.optString("engine"),TranslationQuality.warning(source,arabic));
  }
 }
 int importReviewed(String json)throws JSONException{return persistentReviewed.importPack(json);}
 int importComparisonHistory(BufferedReader input)throws IOException{
  int imported=0;
  long characters=0;
  for(String line;(line=input.readLine())!=null;){
   characters+=line.length()+1L;
   if(characters>24_100_000)throw new IOException("History too large");
   if(line.length()>32_000)continue;
   try{
    JSONObject row=new JSONObject(line);
    boolean phone=row.has("id")&&row.has("mode")&&row.has("engine")&&!row.has("type");
    if(phone&&(row.optBoolean("reported")||row.optInt("rating")<0||!row.optString("quality_warning").isBlank()))continue;
    String game=row.optString(phone?"game":"Game");
    String source=row.optString(phone?"source":"English").trim(),arabic=row.optString(phone?"arabic":"Arabic").trim();
    if(game.isBlank()||game.length()>200||source.isEmpty()||source.length()>1200||arabic.isEmpty()||arabic.length()>1800
        ||!row.isNull("Error")&&!row.optString("Error").isBlank()
        ||!TranslationQuality.warning(source,arabic).isEmpty()||FormalArabic.needsRephrase(source,arabic))continue;
    if(memory.rememberIfAbsent(game,source,arabic))imported++;
   }catch(JSONException ignored){}
  }
  checkpoint();
  return imported;
 }
 String remembered(String game,String source){
  String local=memory.getWithTerminalPunctuation(game,source);
  return local==null?SharedDialogueMemory.lookup(game,source):local;
 }
 void rememberArea(String game,String source,String arabic){
  if(TranslationQuality.warning(source,arabic).isEmpty()&&!FormalArabic.needsRephrase(source,arabic))
   memory.rememberIfAbsent(game,source,arabic);
 }
 static void checkpointLoaded(){DialogueStore loaded=instance;if(loaded!=null)loaded.checkpoint();}
 void checkpoint(){memory.checkpoint();}
 private void remember(String game,String source,String arabic,String engine,String warning){
  if(warning.isEmpty()&&(DialogueMemory.isDeepL(engine)||(!engine.startsWith("ذاكرة")&&!engine.startsWith("ترجمة محفوظة")&&memory.get(game,source)==null)))memory.remember(game,source,arabic);
 }
 synchronized void add(String game,String mode,String source,String arabic,String engine){add(game,mode,source,arabic,engine,0,0,0);}
 synchronized void add(String game,String mode,String source,String arabic,String engine,long readMs,long translationMs,long totalMs){add(game,mode,source,arabic,engine,readMs,translationMs,totalMs,-1,0);}
 synchronized void add(String game,String mode,String source,String arabic,String engine,long readMs,long translationMs,long totalMs,long inferenceMs,long queueMs){
  add(game,mode,source,arabic,engine,readMs,translationMs,totalMs,inferenceMs,queueMs,null);
 }
 synchronized void add(String game,String mode,String source,String arabic,String engine,long readMs,long translationMs,long totalMs,long inferenceMs,long queueMs,String archive){
  if(source.length()>2000||arabic.length()>3000)return;
  game=game.substring(0,Math.min(200,game.length()));engine=engine.substring(0,Math.min(200,engine.length()));
  boolean duplicate=false;
  if(!lines.isEmpty()){JSONObject previous=lines.get(lines.size()-1);duplicate=source.equals(previous.optString("source"))&&arabic.equals(previous.optString("arabic"))&&game.equals(previous.optString("game"))&&mode.equals(previous.optString("mode"))&&engine.equals(previous.optString("engine"));}
  if(duplicate&&archive==null)return;
  String warning=TranslationQuality.warning(source,arabic);
  if(!duplicate)remember(game,source,arabic,engine,warning);
  try{JSONObject entry=new JSONObject().put("id",++nextId).put("time",System.currentTimeMillis()).put("game",game).put("mode",mode).put("source",source).put("arabic",arabic).put("engine",engine).put("reviewed",false).put("read_ms",readMs).put("translation_ms",translationMs).put("total_ms",totalMs).put("inference_ms",inferenceMs).put("queue_ms",queueMs).put("quality_warning",warning);
   if(!duplicate){lines.add(entry);while(lines.size()>200)lines.remove(0);changed();}
   if(archive!=null)writer.execute(()->{
    try{archives.append(archive,entry.toString());}
    catch(IOException error){android.util.Log.w("DialogueStore","Unable to save session archive.");}
   });
  }catch(JSONException ignored){}
 }
 File[] sessionArchives(){return archives.list();}
 void copySessionArchive(String name,OutputStream out)throws IOException{archives.copy(name,out);}
 synchronized JSONArray snapshot(){try{return new JSONArray(new JSONArray(lines).toString());}catch(JSONException e){return new JSONArray();}}
 synchronized void revise(long id,String arabic){if(arabic.trim().isEmpty()||arabic.length()>3000)throw new IllegalArgumentException();for(JSONObject entry:lines)if(entry.optLong("id")==id){persistentReviewed.put(entry.optString("game"),entry.optString("source"),arabic.trim());try{if(!entry.has("original_arabic"))entry.put("original_arabic",entry.optString("arabic"));entry.put("arabic",arabic.trim()).put("reviewed",true);changed();}catch(JSONException ignored){}return;}}
 synchronized String reviewed(String game,String source){
  String key=source.trim().replaceAll("\\s+"," ");if(game==null||game.trim().isEmpty()||key.isEmpty())return null;
  String durable=persistentReviewed.get(game,source);if(durable!=null)return durable;
  for(int i=lines.size()-1;i>=0;i--){JSONObject e=lines.get(i);if(e.optBoolean("reviewed")&&game.equals(e.optString("game"))&&key.equals(e.optString("source").trim().replaceAll("\\s+"," ")))return e.optString("arabic");}return null;
 }
 synchronized void rate(long id,int rating){if(rating!=1&&rating!=-1)throw new IllegalArgumentException();for(JSONObject e:lines)if(e.optLong("id")==id){try{e.put("rating",rating);if(rating<0)forget(e);changed();}catch(JSONException ignored){}return;}}
 synchronized void flag(long id){for(JSONObject e:lines)if(e.optLong("id")==id){try{e.put("reported",true);forget(e);changed();}catch(JSONException ignored){}return;}}
 private void forget(JSONObject entry){memory.forget(entry.optString("game"),entry.optString("source"),entry.optString("arabic"));}
 synchronized void clear(){persistentReviewed.clear();memory.clear();lines.clear();changed();writer.execute(()->{
  try{archives.clear();}catch(IOException error){android.util.Log.w("DialogueStore","Unable to clear session archives.");}
 });try{java.nio.file.Files.write(file.toPath(),"[]".getBytes(StandardCharsets.UTF_8));}catch(IOException e){throw new IllegalStateException("Cannot clear history",e);}}
 void flush()throws Exception{writer.submit(()->{}).get(10,TimeUnit.SECONDS);}
 synchronized String pack(String game,boolean reviewedOnly)throws Exception{
  JSONObject pairs=new JSONObject();Set<String> conflicts=new HashSet<>();
  if(reviewedOnly){JSONArray saved=persistentReviewed.forGame(game);for(int i=0;i<saved.length();i++){JSONObject e=saved.getJSONObject(i);pairs.put(e.getString("source"),e.getString("arabic"));}}
  for(JSONObject e:lines)if(game.equals(e.optString("game"))&&(!reviewedOnly||e.optBoolean("reviewed"))){String source=e.getString("source"),arabic=e.getString("arabic");if(reviewedOnly&&persistentReviewed.get(game,source)!=null)continue;if(pairs.has(source)&&!pairs.getString(source).equals(arabic))conflicts.add(source);else pairs.put(source,arabic);}
  for(String source:conflicts)pairs.remove(source);
  if(pairs.length()==0)throw new IllegalArgumentException("No lines");
  return new JSONObject().put("format","arabic-games-pack-v1").put("game",game).put("source","en").put("target","ar").put("reviewed_only",reviewedOnly).put("notice",reviewedOnly?"User reviewed":"Machine translations: review before reuse").put("lines",pairs).toString(2);
 }
 private void changed(){revision++;if(writing)return;writing=true;writer.execute(()->{
  while(true){long saved;String json;synchronized(this){saved=revision;json=snapshot().toString();}
   // Disk/flash can stall for seconds. Never hold the reader's monitor during I/O.
   try{sink.write(file,json);}catch(IOException ignored){}
   synchronized(this){if(saved==revision){writing=false;return;}}
  }
 });}
}
