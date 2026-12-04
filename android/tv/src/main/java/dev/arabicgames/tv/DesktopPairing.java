// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.tv;
import java.net.*;import java.nio.charset.StandardCharsets;import java.security.*;import javax.crypto.Mac;import javax.crypto.spec.SecretKeySpec;import java.util.*;import java.util.function.Consumer;
/** Short-lived TV-side LAN pairing; discovery never contains the user's numeric code. */
final class DesktopPairing implements AutoCloseable{
 private final DatagramSocket socket;private final String code,salt;private final java.util.function.BiConsumer<String,Boolean> paired;private volatile boolean closed;private final long expires=System.nanoTime()+300_000_000_000L;private final Map<String,String> challenges=new HashMap<>();private int badProofs;
 DesktopPairing(String code,int port,Consumer<String> paired)throws Exception{this(code,port,(address,phone)->paired.accept(address));}
 DesktopPairing(String code,int port,java.util.function.BiConsumer<String,Boolean> paired)throws Exception{this.code=code;this.paired=paired;byte[] random=new byte[16];new SecureRandom().nextBytes(random);salt=hex(random);socket=new DatagramSocket(null);socket.setReuseAddress(true);socket.bind(new InetSocketAddress(port));socket.setSoTimeout(1000);Thread worker=new Thread(this::receive,"tv-code-pairing");worker.setDaemon(true);worker.start();}
 static String hex(byte[] b){StringBuilder s=new StringBuilder();for(byte v:b)s.append(String.format(Locale.ROOT,"%02x",v&255));return s.toString();}
 static String proof(String code,String nonce,String salt,String purpose)throws Exception{Mac mac=Mac.getInstance("HmacSHA256");mac.init(new SecretKeySpec(code.getBytes(StandardCharsets.US_ASCII),"HmacSHA256"));return hex(mac.doFinal((nonce+"|"+salt+"|"+purpose).getBytes(StandardCharsets.US_ASCII)));}
 static boolean privateIp(InetAddress ip){return dev.arabicgames.Pairing.privateIpv4(ip.getHostAddress());}
 private void receive(){try{while(!closed&&System.nanoTime()<expires){try{byte[] bytes=new byte[256];DatagramPacket packet=new DatagramPacket(bytes,bytes.length);socket.receive(packet);if(!privateIp(packet.getAddress()))continue;String[] p=new String(packet.getData(),0,packet.getLength(),StandardCharsets.US_ASCII).split(" ");if(p.length<2||!p[1].matches("[a-f0-9]{32}"))continue;String key=packet.getAddress().getHostAddress()+":"+packet.getPort();String reply=null;
  if(p.length==2&&p[0].equals("AGTV_DISCOVER_V1")){if(challenges.size()>=16&&!challenges.containsKey(key))continue;challenges.put(key,p[1]);reply="AGTV_CHALLENGE_V1 "+p[1]+" "+salt;}
  else if((p.length==4||p.length==5&&p[4].equals("phone"))&&p[0].equals("AGTV_AUTH_V1")&&p[1].equals(challenges.get(key))&&p[2].matches("[0-9]{1,5}")&&p[3].matches("[a-f0-9]{64}")&&badProofs<20){int port=Integer.parseInt(p[2]);if(port<1||port>65535)continue;boolean phone=p.length==5;String wanted=proof(code,p[1],salt,p[2]+(phone?"|phone":""));if(!MessageDigest.isEqual(wanted.getBytes(StandardCharsets.US_ASCII),p[3].getBytes(StandardCharsets.US_ASCII))){badProofs++;continue;}reply="AGTV_OK_V1 "+p[1]+" "+proof(code,p[1],salt,"ok");byte[] response=reply.getBytes(StandardCharsets.US_ASCII);socket.send(new DatagramPacket(response,response.length,packet.getSocketAddress()));paired.accept(packet.getAddress().getHostAddress()+":"+port,phone);return;}
  if(reply!=null){byte[] response=reply.getBytes(StandardCharsets.US_ASCII);socket.send(new DatagramPacket(response,response.length,packet.getSocketAddress()));}
 }catch(SocketTimeoutException wait){}}}catch(Exception ignored){}finally{socket.close();}}
 int port(){return socket.getLocalPort();}
 @Override public void close(){closed=true;socket.close();}
}
