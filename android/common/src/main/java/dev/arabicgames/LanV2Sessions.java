// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;

/** Source-only LAN v2 session registry; transport must be authenticated TLS.
 * This class is not a TLS implementation and must not be used to protect plaintext traffic.
 * Pairing ticket/peer confirmation happens locally, outside this registry.
 * Memory-only, short-lived credentials; no key export/logging except initial provisioning. */
public final class LanV2Sessions {
 private static final int MAX_SESSIONS=8, MAX_CHALLENGES=8;
 private static final long SESSION_MS=24L*60*60*1000, CHALLENGE_MS=15000;
 private static final java.security.SecureRandom RNG=new java.security.SecureRandom();
 private final java.util.function.LongSupplier now;
 private final java.util.Map<String,Session> sessions=new java.util.HashMap<>();
 public LanV2Sessions(){this(()->System.nanoTime()/1_000_000L);}
 LanV2Sessions(java.util.function.LongSupplier now){this.now=java.util.Objects.requireNonNull(now);}
 private static final class Session {
  final String peer,device; final byte[] key; final long expires;
  final java.util.Map<String,Challenge> pending=new java.util.HashMap<>();
  Session(String peer,String device,byte[] key,long expires){this.peer=peer;this.device=device;this.key=key;this.expires=expires;}
 }
 private static final class Challenge {
  final String path; final long expires;
  Challenge(String path,long expires){this.path=path;this.expires=expires;}
 }
 public static final class Issued {
  public final String id;
  private final byte[] key;
  private Issued(String id,byte[] key){this.id=id;this.key=key.clone();}
  /** Call only to provision over the confirmed pinned HTTPS pairing connection; caller clears copy. */
  public byte[] copyKey(){return key.clone();}
  public void destroy(){java.util.Arrays.fill(key,(byte)0);}
  @Override public String toString(){return "LAN v2 credential [redacted]";}
 }
 // A strict private IPv4 address. No DNS parsing or alternate numeric spellings.
 static boolean privatePeer(String peer){
  if(peer==null||!peer.matches("(?:[0-9]{1,3}\\.){3}[0-9]{1,3}"))return false;
  String[] p=peer.split("\\.",-1);int[] n=new int[4];
  for(int i=0;i<4;i++){if(p[i].length()>1&&p[i].startsWith("0"))return false;n[i]=Integer.parseInt(p[i]);if(n[i]>255)return false;}
  return n[0]==10||n[0]==172&&n[1]>=16&&n[1]<=31||n[0]==192&&n[1]==168;
 }
 static boolean validId(String s){return s!=null&&s.matches("[a-f0-9]{32}");}
 static boolean validProof(String s){return s!=null&&s.matches("[a-f0-9]{64}");}
 /** Exact fixed or opaque-identifier read routes only. No path normalization, query, or mutation routes. */
 public static boolean allowedPath(String path){
  return "/v2/events".equals(path)||"/v2/latest".equals(path)||path!=null&&path.matches("/v2/audio/[a-f0-9]{32}");
 }
 private static byte[] bytes(int size){byte[] b=new byte[size];RNG.nextBytes(b);return b;}
 private static String hex(byte[] data){StringBuilder s=new StringBuilder(data.length*2);for(byte v:data)s.append(String.format(java.util.Locale.ROOT,"%02x",v&255));return s.toString();}
 private static String id(){return hex(bytes(16));}
 /** One-time local operator approval and authenticated pinned TLS are mandatory. No re-pair downgrade. */
 public synchronized Issued issueConfirmed(String peer,String device,boolean locallyApproved,boolean authenticatedTls){
  if(!locallyApproved||!authenticatedTls||!privatePeer(peer)||!validId(device))return null;
  long t=now.getAsLong();prune(t);
  String previous=null;for(var e:sessions.entrySet())if(e.getValue().device.equals(device)){previous=e.getKey();break;}
  if(previous!=null)revoke(previous); // caller must close any existing authorized stream
  if(sessions.size()>=MAX_SESSIONS)return null;
  String id;do{id=id();}while(sessions.containsKey(id));
  byte[] key=bytes(32);sessions.put(id,new Session(peer,device,key,t+SESSION_MS));return new Issued(id,key);
 }
 private void prune(long t){
  var it=sessions.entrySet().iterator();
  while(it.hasNext()){var s=it.next().getValue();if(t>=s.expires){java.util.Arrays.fill(s.key,(byte)0);it.remove();}else s.pending.values().removeIf(c->t>=c.expires);}
 }
 private Session active(String id,String peer,long t,boolean authenticatedTls){
  if(!authenticatedTls||!validId(id)||!privatePeer(peer))return null;prune(t);
  var s=sessions.get(id);return s!=null&&s.peer.equals(peer)?s:null;
 }
 public synchronized String challenge(String id,String peer,String path,boolean authenticatedTls){
  if(!allowedPath(path))return null;long t=now.getAsLong();var s=active(id,peer,t,authenticatedTls);
  if(s==null||s.pending.size()>=MAX_CHALLENGES)return null;
  String nonce;do{nonce=id();}while(s.pending.containsKey(nonce));
  s.pending.put(nonce,new Challenge(path,t+CHALLENGE_MS));return nonce;
 }
 /** Same ASCII canonical bytes as the .NET reference. No body-bearing methods supported. */
 public static String proof(byte[] key,String id,String nonce,String path){
  if(key==null||key.length!=32||!validId(id)||!validId(nonce)||!allowedPath(path))throw new IllegalArgumentException("bad LAN v2 proof input");
  try{
   var mac=javax.crypto.Mac.getInstance("HmacSHA256");mac.init(new javax.crypto.spec.SecretKeySpec(key,"HmacSHA256"));
   return hex(mac.doFinal(("DEX-LAN-V2\n"+id+"\n"+nonce+"\nGET\n"+path).getBytes(java.nio.charset.StandardCharsets.US_ASCII)));
  }catch(java.security.GeneralSecurityException e){throw new IllegalStateException("LAN v2 crypto unavailable",e);}
 }
 public synchronized boolean authorize(String id,String peer,String nonce,String method,String path,String supplied,boolean authenticatedTls){
  if(!validId(nonce))return false;long t=now.getAsLong();var s=active(id,peer,t,authenticatedTls);if(s==null)return false;
  var c=s.pending.remove(nonce); // consume even on failed/malformed proof by same peer
  if(c==null||t>=c.expires||!"GET".equals(method)||!c.path.equals(path)||!validProof(supplied))return false;
  var expected=proof(s.key,id,nonce,path);
  return java.security.MessageDigest.isEqual(expected.getBytes(java.nio.charset.StandardCharsets.US_ASCII),supplied.getBytes(java.nio.charset.StandardCharsets.US_ASCII));
 }
 /** Recheck before every frame/audio send; caller must close the transport immediately on revocation/expiry. */
 public synchronized boolean isActive(String id,String peer,boolean authenticatedTls){return active(id,peer,now.getAsLong(),authenticatedTls)!=null;}
 public synchronized boolean revoke(String id){var s=sessions.remove(id);if(s==null)return false;java.util.Arrays.fill(s.key,(byte)0);s.pending.clear();return true;}
 public synchronized void clear(){for(var s:sessions.values()){java.util.Arrays.fill(s.key,(byte)0);s.pending.clear();}sessions.clear();}
}
