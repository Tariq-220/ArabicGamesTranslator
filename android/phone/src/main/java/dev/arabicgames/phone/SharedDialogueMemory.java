// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.content.Context;
import android.content.SharedPreferences;
import java.io.*;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.util.*;
import java.util.concurrent.*;
import org.json.*;

final class SharedDialogueMemory {
    static final String HOME = "https://dex-community-translation-memory.pearlypause512.chatgpt.site";
    private static final int MAX_PACK = 4_000_000;
    private static final long REFRESH_MS = 6 * 60 * 60 * 1000L;
    private static final ScheduledExecutorService WORK = Executors.newSingleThreadScheduledExecutor();
    private static final LinkedHashMap<String, JSONObject> QUEUE = new LinkedHashMap<>();
    private static volatile Map<String,String> pack = Collections.emptyMap();
    private static volatile boolean enabled;
    private static long nextRefresh;
    private static boolean uploadScheduled;

    private static SharedPreferences settings(Context context) {
        return context.getSharedPreferences("shared_dialogue", Context.MODE_PRIVATE);
    }

    static void start(Context context) {
        Context app = context.getApplicationContext();
        enabled = settings(app).getBoolean("receive", true);
        if (enabled) WORK.execute(() -> refresh(app));
    }

    static void setReceive(Context context, boolean receive) {
        settings(context).edit().putBoolean("receive", receive).apply();
        start(context);
    }

    static boolean receives(Context context) {
        return settings(context).getBoolean("receive", true);
    }

    static void saveToken(Context context, String token) throws Exception {
        token = token.trim();
        if (!token.isEmpty() && !token.matches("[a-f0-9]{64}")) throw new IllegalArgumentException("Invalid contribution token");
        AiPreferences.saveIsolatedKey(context, "shared-dialogue", token);
        settings(context).edit().putBoolean("contribute", !token.isEmpty()).apply();
        if (token.isEmpty()) WORK.execute(QUEUE::clear);
    }

    static String lookup(String game, String source) {
        return enabled ? pack.get(key(game, source)) : null;
    }

    private static String key(String game,String source) {
        return GameNames.key(game)+"\n"+source.trim().replaceAll("\\s+"," ");
    }

    static Map<String,String> parse(BufferedReader reader) throws IOException {
        Map<String,String> entries = new HashMap<>();
        int size = 0;
        for (String line; (line=reader.readLine())!=null;) {
            size += line.length() + 1;
            if (size > MAX_PACK || entries.size() >= 15000) throw new IOException("Invalid shared memory size");
            try {
                JSONObject row = new JSONObject(line);
                String game = row.optString("Game"), source = row.optString("English"), arabic = row.optString("Arabic");
                if (game.isBlank() || source.isBlank() || source.length()>1200 || arabic.isBlank() || arabic.length()>1800
                        || !TranslationQuality.warning(source,arabic).isEmpty() || FormalArabic.needsRephrase(source,arabic)) continue;
                entries.put(key(game,source),arabic);
            } catch(JSONException ignored) {}
        }
        return Collections.unmodifiableMap(entries);
    }

    private static HttpURLConnection connect(String route) throws IOException {
        HttpURLConnection net = (HttpURLConnection)new URL(HOME+route).openConnection();
        net.setInstanceFollowRedirects(false);
        net.setConnectTimeout(3500);
        net.setReadTimeout(4000);
        return net;
    }

    private static void refresh(Context context) {
        long now=System.currentTimeMillis();
        if (now<nextRefresh || !receives(context)) return;
        nextRefresh=now+15*60*1000L;
        File cache=new File(context.getFilesDir(),"shared-game-dialogue.jsonl");
        if (pack.isEmpty() && cache.isFile()) {
            try (var input=Files.newBufferedReader(cache.toPath(),StandardCharsets.UTF_8)) {
                pack=parse(input);
            } catch(IOException ignored) {}
        }
        HttpURLConnection net=null;
        File temp=new File(cache.getPath()+".tmp");
        try {
            net=connect("/v1/pack");
            String tag=settings(context).getString("etag","");
            if (cache.isFile()&&!pack.isEmpty()&&!tag.isEmpty()) net.setRequestProperty("If-None-Match",tag);
            int status=net.getResponseCode();
            if(status==304){ nextRefresh=now+REFRESH_MS;return; }
            if(status!=200) return;
            try(InputStream input=net.getInputStream(); OutputStream out=Files.newOutputStream(temp.toPath())){
                byte[] bytes=new byte[8192];int count=0;
                for(int n;(n=input.read(bytes))!=-1;){
                    count+=n;if(count>MAX_PACK)throw new IOException("Shared memory is too large");
                    out.write(bytes,0,n);
                }
            }
            Map<String,String> updated;
            try(var input=Files.newBufferedReader(temp.toPath(),StandardCharsets.UTF_8)){ updated=parse(input); }
            if(updated.isEmpty())return;
            Files.move(temp.toPath(),cache.toPath(),StandardCopyOption.REPLACE_EXISTING);
            pack=updated;
            settings(context).edit().putString("etag",net.getHeaderField("ETag")).apply();
            nextRefresh=now+REFRESH_MS;
        } catch(IOException ignored) {
            // Continue using the last verified pack and the on-device memory.
        } finally {
            if(net!=null)net.disconnect();
            temp.delete();
        }
    }

    static void offer(Context context,String game,String source,String arabic) {
        Context app=context.getApplicationContext();
        if(!settings(app).getBoolean("contribute",false) || !game.matches("gta6|rdr2")
                ||source.length()<2||source.length()>500||arabic.length()<2||arabic.length()>800
                || !TranslationQuality.warning(source,arabic).isEmpty() || FormalArabic.needsRephrase(source,arabic))return;
        String privatePattern="(?is).*(?:https?://|www\\.|[\\w.+-]+@[\\w.-]+\\.[a-z]{2,}|\\b(?:bearer|api[_ -]?key|password)\\b|(?:\\d[ -]?){8}).*";
        if(source.matches(privatePattern)||arabic.matches(privatePattern))return;
        WORK.execute(()->{
            if(!settings(app).getBoolean("contribute",false))return;
            try {
                if(QUEUE.size()>=64)QUEUE.remove(QUEUE.keySet().iterator().next());
                QUEUE.put(key(game,source),new JSONObject().put("game",game).put("source",source).put("arabic",arabic));
                schedule(app);
            }catch(JSONException ignored){}
        });
    }

    private static void schedule(Context context){
        if(uploadScheduled)return;
        uploadScheduled=true;
        WORK.schedule(()->{uploadScheduled=false;send(context);},30,TimeUnit.SECONDS);
    }

    private static void send(Context context){
        if(!settings(context).getBoolean("contribute",false)||QUEUE.isEmpty())return;
        HttpURLConnection net=null;
        try{
            String token=AiPreferences.key(context,"shared-dialogue");
            if(token.isEmpty())return;
            List<String> keys=new ArrayList<>(QUEUE.keySet());
            keys=keys.subList(0,Math.min(16,keys.size()));
            JSONArray rows=new JSONArray();
            for(String key:keys)rows.put(QUEUE.get(key));
            byte[] bytes=rows.toString().getBytes(StandardCharsets.UTF_8);
            net=connect("/v1/contribute");
            net.setRequestMethod("POST");
            net.setRequestProperty("Authorization","Bearer "+token);
            net.setRequestProperty("Content-Type","application/json");
            net.setDoOutput(true);
            net.setFixedLengthStreamingMode(bytes.length);
            try(OutputStream out=net.getOutputStream()){out.write(bytes);}
            int status=net.getResponseCode();
            if(status==200||status==400){for(String key:keys)QUEUE.remove(key);if(!QUEUE.isEmpty())schedule(context);}
            if(status==401){settings(context).edit().putBoolean("contribute",false).apply();QUEUE.clear();}
        }catch(Exception ignored){
            // A later contribution can retry the pending batch.
        }finally{if(net!=null)net.disconnect();}
    }
}
