// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import fi.iki.elonen.NanoHTTPD;
import org.json.JSONObject;import org.json.JSONException;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.*;

final class RelayServer extends NanoHTTPD {
 final String code;private final android.content.Context context;
 static volatile RelayServer active;
 private String pendingTicket,pendingIp;private long pendingUntil;private boolean approved;
 synchronized String pendingChallenge(){return pendingTicket!=null&&System.nanoTime()/1_000_000<pendingUntil&&!approved?pendingTicket.substring(0,6):null;}
 synchronized void approve(String challenge,boolean accept){if(challenge.equals(pendingChallenge())){if(accept)approved=true;else pendingUntil=0;}}
 private Response pairing(IHTTPSession s){
  if(!dev.arabicgames.Pairing.privateIpv4(s.getRemoteIpAddress())||s.getHeaders().containsKey("origin"))return newFixedLengthResponse(Response.Status.FORBIDDEN,"text/plain","Local app only");
  if("/hello".equals(s.getUri()))return newFixedLengthResponse(Response.Status.OK,"application/json","{\"app\":\"arabicgames-phone\",\"pairing\":1}");
  String ticket=s.getParms().get("ticket");if(ticket==null||!ticket.matches("[a-f0-9]{32}"))return newFixedLengthResponse(Response.Status.BAD_REQUEST,"text/plain","Invalid ticket");
  long now=System.nanoTime()/1_000_000;
  if(pendingTicket==null||now>=pendingUntil){pendingTicket=ticket;pendingIp=s.getRemoteIpAddress();pendingUntil=now+60000;approved=false;}
  if(!ticket.equals(pendingTicket)||!s.getRemoteIpAddress().equals(pendingIp))return newFixedLengthResponse(Response.Status.SERVICE_UNAVAILABLE,"text/plain","Pairing busy");
  Response r=newFixedLengthResponse(Response.Status.OK,"application/json",approved?"{\"code\":\""+code+"\"}":"{\"pending\":true}");r.addHeader("Cache-Control","no-store");return r;
 }
 private final Map<String,JSONObject> areaState=new LinkedHashMap<>();private final Map<String,Long> areaUntil=new HashMap<>();
 private final Map<String,String> linkedScreens=new HashMap<>(),stagedScreens=new HashMap<>();private final Map<String,Long> stagedUntil=new HashMap<>();
 synchronized void linkScreen(String ip,String tvCode){if((linkedScreens.size()<8||linkedScreens.containsKey(ip))&&dev.arabicgames.Pairing.privateIpv4(ip)&&tvCode.matches("[0-9]{8}"))linkedScreens.put(ip,tvCode);}
 synchronized String onlyLinkedScreenAddress(){
  return linkedScreens.size()==1?linkedScreens.keySet().iterator().next():"";
 }
 synchronized void unlinkScreen(String ip){linkedScreens.remove(ip);}
 synchronized void stageScreen(String ip,String code){if(dev.arabicgames.Pairing.privateIpv4(ip)&&(stagedScreens.size()<8||stagedScreens.containsKey(ip))){stagedScreens.put(ip,code);stagedUntil.put(ip,System.nanoTime()/1_000_000+8000);}}
 synchronized void unstageScreen(String ip){stagedScreens.remove(ip);stagedUntil.remove(ip);}
 synchronized void confirmScreen(String ip,String code){linkScreen(ip,code);if(context!=null&&linkedScreens.containsKey(ip))context.getSharedPreferences("relay",0).edit().putString("linked-screens",new JSONObject(linkedScreens).toString()).apply();}
 private String lastText;private long lastUntil,revision=System.currentTimeMillis()*1000L;
 private final Map<String,Long> pollingSeen=new ConcurrentHashMap<>();
 private final Set<Stream> streams = ConcurrentHashMap.newKeySet();
 private final Map<String,Stream> receivers=new ConcurrentHashMap<>();
 private final long heartbeatMs;
 private final Map<String,long[]> attempts = new LinkedHashMap<>();
 RelayServer(String code) { this(code,8787); }
 RelayServer(String code,int port) { this(code,port,2500); }
 RelayServer(String code,int port,long heartbeatMs){this(code,port,heartbeatMs,null);}
 RelayServer(String code,android.content.Context context){this(code,8787,2500,context);}
 private RelayServer(String code,int port,long heartbeatMs,android.content.Context context){super(port);this.code=code;this.heartbeatMs=heartbeatMs;this.context=context==null?null:context.getApplicationContext();if(this.context!=null)try{JSONObject saved=new JSONObject(this.context.getSharedPreferences("relay",0).getString("linked-screens","{}"));for(java.util.Iterator<String> keys=saved.keys();keys.hasNext();){String ip=keys.next();linkScreen(ip,saved.optString(ip));}}catch(JSONException ignored){}active=this;}
 int clients() { long now=System.nanoTime()/1_000_000;pollingSeen.entrySet().removeIf(e->now-e.getValue()>5000);Set<String> active=new HashSet<>(receivers.keySet());active.addAll(pollingSeen.keySet());return active.size(); }
 boolean hasStreamingScreen(){return !receivers.isEmpty();}
 private synchronized boolean allowed(String ip, String supplied) {
  long now=System.nanoTime()/1_000_000;
  long[] a=attempts.get(ip);
  if(a==null || now-a[0]>60000) { if(attempts.size()>256)attempts.clear(); a=new long[]{now,0};attempts.put(ip,a); }
  if(a[1]>=8)return false;
  if(!code.equals(supplied)&&!(supplied!=null&&(supplied.equals(linkedScreens.get(ip))||now<stagedUntil.getOrDefault(ip,0L)&&supplied.equals(stagedScreens.get(ip))))){a[1]++;return false;}return true;
 }
 @Override public synchronized Response serve(IHTTPSession session) {
  if(session.getMethod()!=Method.GET)return newFixedLengthResponse(Response.Status.METHOD_NOT_ALLOWED,"text/plain","GET only");
  if("/hello".equals(session.getUri())||"/pair".equals(session.getUri()))return pairing(session);
  if(!allowed(session.getRemoteIpAddress(),session.getParms().get("code")))return newFixedLengthResponse(Response.Status.FORBIDDEN,"text/plain","Pairing code required; retry after 60 seconds");
  if("/screen".equals(session.getUri())){Response page=newFixedLengthResponse(Response.Status.OK,"text/html; charset=utf-8",SecondScreenPage.HTML);page.addHeader("Cache-Control","no-store");page.addHeader("Referrer-Policy","no-referrer");page.addHeader("X-Frame-Options","DENY");return page;}
  String receiver=session.getParms().get("receiver");if(receiver==null||!receiver.matches("[A-Za-z0-9-]{8,80}"))receiver=session.getRemoteIpAddress();
  if("/latest".equals(session.getUri())){
   if(pollingSeen.size()<16||pollingSeen.containsKey(receiver))pollingSeen.put(receiver,System.nanoTime()/1_000_000);
   long left=lastUntil-System.nanoTime()/1_000_000;boolean active=lastText!=null&&left>0;
   try{String json=new JSONObject().put("revision",revision).put("active",active).put("text",active?lastText:"").put("duration",active?left:0).put("style",new JSONObject(styleJson())).put("areas",liveAreas()).toString();Response r=newFixedLengthResponse(Response.Status.OK,"application/json; charset=utf-8",json);r.addHeader("Cache-Control","no-store");return r;}catch(Exception e){return newFixedLengthResponse(Response.Status.INTERNAL_ERROR,"text/plain","Unavailable");}
  }
  if(!"/events".equals(session.getUri()))return newFixedLengthResponse(Response.Status.NOT_FOUND,"text/plain","Not found");
  Stream old=receivers.remove(receiver);if(old!=null)old.close();
  if(streams.size()>=8)return newFixedLengthResponse(Response.Status.SERVICE_UNAVAILABLE,"text/plain","Receiver limit reached");
  Stream stream=new Stream(receiver);streams.add(stream);receivers.put(receiver,stream);if(context!=null)stream.offer("style",("event: style\ndata: "+styleJson()+"\n\n").getBytes(StandardCharsets.UTF_8));
  long remaining=lastUntil-System.nanoTime()/1_000_000;if(lastText!=null&&remaining>0)stream.offer("dialogue",caption(lastText,(int)remaining,revision));
  for(JSONObject area:liveAreaValues())stream.offer("area:"+area.optString("id"),event("area",area.toString()));
  Response r=newChunkedResponse(Response.Status.OK,"text/event-stream; charset=utf-8",stream);
  r.addHeader("Cache-Control","no-store");r.addHeader("X-Content-Type-Options","nosniff");return r;
 }
 synchronized void subtitle(String arabic,int ms) {
  lastText=arabic;lastUntil=System.nanoTime()/1_000_000+ms;revision++;
  // Loading a dialogue card parses all saved cards. Snapshot it once per caption
  // so the native view, connection style and placement agree even during edits.
  JSONObject current=card(),style=dialogueStyle(current);
  String wireStyle=style.toString();
  if(context!=null&&!wireStyle.equals(lastStyle)){lastStyle=wireStyle;broadcast("style",wireStyle);}
  localCaption(arabic,ms,false,current,style);
  broadcast("subtitle",captionJson(arabic,ms,revision,current));
 }
 private static final java.util.concurrent.atomic.AtomicLong LOCAL_CAPTION_SEQUENCE=new java.util.concurrent.atomic.AtomicLong();private String lastStyle="";
 private JSONObject card(){return context==null?new JSONObject():ScreenCaptionStyle.dialogue(ReadingCards.dialogue(context));}
 private String styleJson(){return dialogueStyle(card()).toString();}
 private static JSONObject dialogueStyle(JSONObject c){try{return new JSONObject().put("fontSize",c.optInt("fontSize",28)).put("background",c.optInt("background",72)).put("appearance",new JSONObject().put("font",c.optString("font","noto")).put("matchSize",c.optBoolean("matchSize",false)).put("boldLabels",c.optBoolean("boldLabels",false)).put("speakerColors",c.optBoolean("speakerColors",true)).put("accent",c.optBoolean("accent",false)).put("accentOpacity",c.optInt("accentOpacity",100)).put("accentStrength",c.optInt("accentStrength",100)).put("backdrop",c.optString("backdrop","game")).put("align",c.optString("align","center")).put("position",c.optString("position","custom")).put("vertical",c.optString("vertical","bottom")).put("outline",c.optBoolean("outline",true)).put("fadeMs",c.optInt("fadeMs",100)).put("speakerColor",c.optString("speakerColor","auto")));}catch(JSONException e){return new JSONObject();}}
 private void localCaption(String text,int ms,boolean clear,JSONObject c,JSONObject style){if(context==null)return;try{Status.areaCaptions.put("dialogue",new JSONObject().put("id","dialogue").put("revision",LOCAL_CAPTION_SEQUENCE.incrementAndGet()).put("clear",clear).put("text",text).put("duration",ms).put("output",c.optJSONObject("output")).put("fontSize",c.optInt("fontSize",28)).put("background",c.optInt("background",72)).put("appearance",style.optJSONObject("appearance")));}catch(JSONException ignored){}}
 private static String captionJson(String text,int ms,long revision,JSONObject card){try{return new JSONObject().put("text",text).put("duration",ms).put("revision",revision).put("customPlacement",true).put("box",card.optJSONObject("output")).toString();}catch(Exception e){return "{}";}}
 private byte[] caption(String text,int ms,long revision){return ("event: subtitle\ndata: "+captionJson(text,ms,revision,card())+"\n\n").getBytes(StandardCharsets.UTF_8);}
 private java.util.List<JSONObject> liveAreaValues(){long now=System.nanoTime()/1_000_000;java.util.List<JSONObject> result=new ArrayList<>();for(String id:new ArrayList<>(areaState.keySet())){long left=areaUntil.getOrDefault(id,0L)-now;if(left<=0){areaState.remove(id);areaUntil.remove(id);continue;}try{result.add(new JSONObject(areaState.get(id).toString()).put("duration",left));}catch(JSONException ignored){}}return result;}
 private org.json.JSONArray liveAreas(){return new org.json.JSONArray(liveAreaValues());}
 synchronized void area(JSONObject value){String id=value.optString("id");if(id.isEmpty())return;if(value.optBoolean("clear")){areaState.remove(id);areaUntil.remove(id);}else if(areaState.size()<16||areaState.containsKey(id)){areaState.put(id,value);areaUntil.put(id,System.nanoTime()/1_000_000+Math.max(1,Math.min(30000,value.optInt("duration",5000))));}broadcast("area","area:"+id,value.toString());}
 synchronized void openTvPanel(){broadcast("settings","{}");}
 synchronized void clear() { lastText=null;lastUntil=0;revision++;if(context!=null){JSONObject current=card();localCaption("",0,true,current,dialogueStyle(current));}broadcast("clear","{\"revision\":"+revision+"}"); }
 private static byte[] event(String event,String json){return ("event: "+event+"\ndata: "+json+"\n\n").getBytes(StandardCharsets.UTF_8);}
 private void broadcast(String event,String json){
  broadcast(event,"subtitle".equals(event)||"clear".equals(event)?"dialogue":event,json);
 }
 private void broadcast(String event,String key,String json){
  byte[] data=event(event,json);for(Stream stream:streams)stream.offer(key,data);
 }
 @Override public void stop() { if(active==this)active=null; for(Stream s:streams)s.close();pollingSeen.clear();super.stop(); }
 private static final class Packet {
  final String key;final byte[] bytes;
  Packet(String key,byte[] bytes){this.key=key;this.bytes=bytes;}
 }
 private final class Stream extends InputStream {
  final String receiver;
  Stream(String receiver){this.receiver=receiver;}
  final ArrayBlockingQueue<Packet> queue=new ArrayBlockingQueue<>(32);
  volatile boolean closed;byte[] current=new byte[0];int pos;
  void offer(String key,byte[] data) {
   if(closed)return;
   queue.removeIf(packet->packet.key.equals(key));
   Packet next=new Packet(key,data);
   if(!queue.offer(next)){queue.poll();queue.offer(next);}
  }
  public int read() throws IOException { byte[] b=new byte[1];int n=read(b,0,1);return n<0?-1:b[0]&255; }
  public int read(byte[] b,int off,int len)throws IOException {
   if(len==0)return 0;if(closed)return -1;
   if(pos>=current.length) {
    Packet packet;
    try { packet=queue.poll(heartbeatMs,TimeUnit.MILLISECONDS); }
    catch(InterruptedException e){Thread.currentThread().interrupt();throw new IOException("Stopped",e);}
    if(closed)return -1;
    current=packet==null?": heartbeat\n\n".getBytes(StandardCharsets.UTF_8):packet.bytes;pos=0;
   }
   int n=Math.min(len,current.length-pos);System.arraycopy(current,pos,b,off,n);pos+=n;return n;
  }
  public void close(){closed=true;streams.remove(this);receivers.remove(receiver,this);queue.clear();queue.offer(new Packet("",new byte[0]));}
 }
}
