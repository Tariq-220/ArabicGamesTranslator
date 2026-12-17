// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;
import java.net.*;import java.nio.charset.StandardCharsets;import java.security.*;import java.util.*;import java.util.function.Consumer;import javax.crypto.Mac;import javax.crypto.spec.SecretKeySpec;
/** Sender for the short-lived LAN TV challenge; never broadcasts the numeric code. */
public final class TvCodeClient {
 public static String normalize(String raw){StringBuilder out=new StringBuilder();for(char c:raw.trim().toCharArray()){int digit=Character.digit(c,10);if(digit>=0)out.append(digit);else if(!Character.isWhitespace(c)&&c!='-')throw new IllegalArgumentException("رمز الشاشة يتكون من 8 أرقام");}if(out.length()!=8)throw new IllegalArgumentException("أدخل رمز الشاشة المكون من 8 أرقام");return out.toString();}
 public static String proof(String code,String nonce,String salt,String purpose)throws Exception{Mac mac=Mac.getInstance("HmacSHA256");mac.init(new SecretKeySpec(code.getBytes(StandardCharsets.US_ASCII),"HmacSHA256"));return hex(mac.doFinal((nonce+"|"+salt+"|"+purpose).getBytes(StandardCharsets.US_ASCII)));}
 private static String hex(byte[] bytes){StringBuilder out=new StringBuilder();for(byte b:bytes)out.append(String.format(Locale.ROOT,"%02x",b&255));return out.toString();}
 public static String pair(String raw,int sourcePort,Consumer<String> beforeAuth)throws Exception{
  try(DatagramSocket socket=new DatagramSocket()){
   return pair(raw,sourcePort,beforeAuth,socket);
  }
 }
 public static String pair(String raw,int sourcePort,Consumer<String> beforeAuth,DatagramSocket socket)throws Exception{
  return pair(raw,sourcePort,beforeAuth,socket,"");
 }
 public static String pair(String raw,int sourcePort,Consumer<String> beforeAuth,DatagramSocket socket,String previousAddress)throws Exception{
  String code=normalize(raw);byte[] random=new byte[16];new SecureRandom().nextBytes(random);String nonce=hex(random);
  Set<InetAddress> targets=new LinkedHashSet<>();
  if(Pairing.privateIpv4(previousAddress))targets.add(InetAddress.getByName(previousAddress));
  for(NetworkInterface nic:Collections.list(NetworkInterface.getNetworkInterfaces()))if(nic.isUp()&&!nic.isLoopback())
   for(InterfaceAddress address:nic.getInterfaceAddresses())
    if(address.getBroadcast()!=null&&Pairing.privateIpv4(address.getAddress().getHostAddress()))targets.add(address.getBroadcast());
  targets.add(InetAddress.getByName("255.255.255.255"));
  socket.setBroadcast(true);socket.setSoTimeout(350);
  long until=System.nanoTime()+7_000_000_000L,next=0;
  Map<String,String> salts=new HashMap<>();
   while(System.nanoTime()<until&&!Thread.currentThread().isInterrupted()){
    if(System.nanoTime()>=next){
     java.io.IOException failure=null;boolean sent=false;
     for(InetAddress ip:targets)try{send(socket,ip,"AGTV_DISCOVER_V1 "+nonce);sent=true;}catch(java.io.IOException routeFailure){failure=routeFailure;}
     if(!sent&&failure!=null)throw failure;
     next=System.nanoTime()+1_000_000_000L;
    }
    byte[] bytes=new byte[256];DatagramPacket packet=new DatagramPacket(bytes,bytes.length);try{socket.receive(packet);}catch(SocketTimeoutException wait){continue;}
    String ip=packet.getAddress().getHostAddress();if(packet.getPort()!=8789||!Pairing.privateIpv4(ip))continue;String[] p=new String(packet.getData(),0,packet.getLength(),StandardCharsets.US_ASCII).split(" ");if(p.length!=3||!nonce.equals(p[1]))continue;
    if(p[0].equals("AGTV_CHALLENGE_V1")&&p[2].matches("[a-f0-9]{32}")){
     if(salts.size()>=16&&!salts.containsKey(ip))continue;
     beforeAuth.accept(ip);
     try{send(socket,packet.getAddress(),"AGTV_AUTH_V1 "+nonce+" "+sourcePort+" "+proof(code,nonce,p[2],sourcePort+"|phone")+" phone");}
     catch(java.io.IOException routeFailure){continue;}
     salts.put(ip,p[2]);
    }
    else if(p[0].equals("AGTV_OK_V1")&&salts.containsKey(ip)&&MessageDigest.isEqual(proof(code,nonce,salts.get(ip),"ok").getBytes(StandardCharsets.US_ASCII),p[2].getBytes(StandardCharsets.US_ASCII)))return ip;
   }
  throw new java.io.IOException("لم تستجب الشاشة؛ تحقق من الرمز واتصال الجهازين بالشبكة نفسها");
 }
 private static void send(DatagramSocket socket,InetAddress ip,String text)throws java.io.IOException{byte[] bytes=text.getBytes(StandardCharsets.US_ASCII);socket.send(new DatagramPacket(bytes,bytes.length,ip,8789));}
}
