// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import java.net.*;
import java.util.*;
final class Status {
 static volatile String cardActivity="";
 static volatile long cardActivityAt;
 static final java.util.concurrent.ConcurrentHashMap<String,org.json.JSONObject> areaCaptions=new java.util.concurrent.ConcurrentHashMap<>();
 static volatile boolean running,captureActive,modelReady,translatorUiVisible;
 static volatile String message="نزّل نموذج العربية ثم ابدأ اختبار ربط التلفزيون.";
 static volatile String code="", source="", arabic="", metrics="";
 static volatile String cloudMetrics="آخر طلب AI: لم يكتمل طلب جديد في هذه الجلسة بعد.";
 static volatile int clients,framesRead;
 static volatile String observedOcr="",rawOcr="";
 /** Prefer Wi-Fi/hotspot addresses over a mobile/VPN interface on multihomed phones. */
 static int networkRank(String name){String n=name.toLowerCase(java.util.Locale.ROOT);if(n.startsWith("tun")||n.startsWith("tap")||n.startsWith("ppp")||n.startsWith("rmnet")||n.startsWith("ccmni"))return 100;return n.startsWith("ap")||n.startsWith("swlan")?0:n.startsWith("wlan")||n.startsWith("wifi")?1:n.startsWith("eth")?2:10;}
 static java.util.List<String> addresses(){java.util.List<java.util.Map.Entry<String,String>> found=new java.util.ArrayList<>();
  try{for(NetworkInterface ni:Collections.list(NetworkInterface.getNetworkInterfaces())){if(!ni.isUp()||ni.isLoopback()||networkRank(ni.getName())>=100)continue;for(InetAddress a:Collections.list(ni.getInetAddresses()))if(a instanceof Inet4Address&&a.isSiteLocalAddress())found.add(new java.util.AbstractMap.SimpleEntry<>(ni.getName(),a.getHostAddress()));}}catch(Exception ignored){}
  found.sort(java.util.Comparator.comparingInt(e->networkRank(e.getKey())));java.util.List<String> result=new java.util.ArrayList<>();for(java.util.Map.Entry<String,String> e:found)if(!result.contains(e.getValue()))result.add(e.getValue());return result;
 }
 static String address(){java.util.List<String> all=addresses();return all.isEmpty()?"غير متصل بشبكة محلية":all.get(0);}
}
