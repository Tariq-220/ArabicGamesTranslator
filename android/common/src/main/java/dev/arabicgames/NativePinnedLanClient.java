// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;

import javax.net.ssl.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.*;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.util.*;
import java.util.regex.Pattern;

/** Native-only Windows v2 receiver transport. No global trust change, no redirects,
 * no HTTP fallback, no credentials in URLs. The ticket/pin must be supplied by the
 * physically trusted sender's explicit local enrollment screen, not LAN discovery.
 * Keep the session in memory only until a separate Keystore migration is reviewed. */
public final class NativePinnedLanClient implements AutoCloseable {
    public static final class Ticket implements AutoCloseable {
        final String host, pin, device; final int port; final byte[] token;
        public Ticket(String host,int port,String pin,String device,byte[] token) {
            if(!LanV2Sessions.privatePeer(host)||port<1||port>65535||!LanV2Sessions.validProof(pin)||
                !LanV2Sessions.validId(device)||token==null||token.length!=32)throw new IllegalArgumentException("Invalid secure LAN enrollment");
            this.host=host;this.port=port;this.pin=pin;this.device=device;this.token=token.clone();
        }
        /** Decodes the sender's locally displayed DEX2 code. Not an internet URL. */
        public static Ticket parse(String input) {
            if(input==null||!input.matches("DEX2-[A-Za-z0-9_-]{115}"))throw new IllegalArgumentException("Invalid secure LAN code");
            byte[] b=Base64.getUrlDecoder().decode(input.substring(5));byte[] secret=null;
            try{
                if(b.length!=86||!Base64.getUrlEncoder().withoutPadding().encodeToString(b).equals(input.substring(5)))
                    throw new IllegalArgumentException("Invalid secure LAN code");
                String address=(b[0]&255)+"."+(b[1]&255)+"."+(b[2]&255)+"."+(b[3]&255);
                int port=(b[4]&255)*256+(b[5]&255);secret=Arrays.copyOfRange(b,54,86);
                return new Ticket(address,port,hex(Arrays.copyOfRange(b,6,38)),hex(Arrays.copyOfRange(b,38,54)),secret);
            }finally{Arrays.fill(b,(byte)0);if(secret!=null)Arrays.fill(secret,(byte)0);}
        }
        public String publicHost(){return host;}
        public String publicPin(){return pin;}
        @Override public void close(){Arrays.fill(token,(byte)0);}
        @Override public String toString(){return "Dex LAN secure ticket [redacted]";}
    }
    public static final class AuthorizationException extends IOException {
        public AuthorizationException(){super("Secure LAN authorization rejected");}
    }
    private final String host,pin,id; private final int port; private final byte[] key;
    private final SSLSocketFactory factory;
    private final Set<HttpsURLConnection> open=Collections.newSetFromMap(new IdentityHashMap<>());
    private boolean closed;
    private NativePinnedLanClient(Ticket t,SSLSocketFactory factory,String id,byte[] key){
        this.host=t.host;this.port=t.port;this.pin=t.pin;this.factory=factory;this.id=id;this.key=key;
    }
    private static byte[] unhex(String s){
        if(s==null||s.length()%2!=0||!s.matches("[a-f0-9]+"))throw new IllegalArgumentException("Invalid hex");
        byte[] out=new byte[s.length()/2];for(int i=0;i<out.length;i++)out[i]=(byte)Integer.parseInt(s.substring(2*i,2*i+2),16);return out;
    }
    private static String hex(byte[] b){
        final char[] alphabet="0123456789abcdef".toCharArray();char[] out=new char[b.length*2];
        for(int i=0;i<b.length;i++){int v=b[i]&255;out[i*2]=alphabet[v>>>4];out[i*2+1]=alphabet[v&15];}return new String(out);
    }
    private static SSLSocketFactory pinnedFactory(String host,String pin) throws GeneralSecurityException {
        final byte[] expected=unhex(pin);
        TrustManager trust=new X509TrustManager(){
            public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}
            public void checkClientTrusted(X509Certificate[] chain,String auth) throws CertificateException {throw new CertificateException("client cert not accepted");}
            public void checkServerTrusted(X509Certificate[] chain,String auth) throws CertificateException {
                if(chain==null||chain.length!=1||chain[0]==null)throw new CertificateException("Pinned TLS identity missing");
                X509Certificate cert=chain[0];cert.checkValidity();
                try {
                    if(!MessageDigest.isEqual(expected,MessageDigest.getInstance("SHA-256").digest(cert.getEncoded())))
                        throw new CertificateException("Pinned TLS identity mismatch");
                    if(cert.getBasicConstraints()!=-1||!cert.getSubjectX500Principal().equals(cert.getIssuerX500Principal()))
                        throw new CertificateException("Expected dedicated self-signed peer certificate");
                    cert.verify(cert.getPublicKey());
                    Collection<List<?>> sans=cert.getSubjectAlternativeNames();
                    boolean exactSan=false;
                    if(sans!=null)for(List<?> san:sans)if(san.size()==2&&Integer.valueOf(7).equals(san.get(0))&&host.equals(san.get(1)))exactSan=true;
                    if(!exactSan)throw new CertificateException("Pinned peer IP SAN mismatch");
                    List<String> eku=cert.getExtendedKeyUsage();
                    if(eku==null||!eku.contains("1.3.6.1.5.5.7.3.1"))throw new CertificateException("Invalid TLS certificate purpose");
                }catch(GeneralSecurityException e){throw new CertificateException("Invalid pinned TLS certificate",e);}
            }
        };
        SSLContext context=SSLContext.getInstance("TLS");
        context.init(null,new TrustManager[]{trust},new SecureRandom());
        return context.getSocketFactory();
    }
    private static HttpsURLConnection connect(String host,int port,SSLSocketFactory factory,String method,String path) throws IOException {
        if(!LanV2Sessions.privatePeer(host)||port<1||port>65535||
            !("/v2/enroll".equals(path)||"/v2/challenge".equals(path)||LanV2Sessions.allowedPath(path)))
            throw new IOException("Invalid secure LAN address or route");
        // Only the selected private IP, never DNS or an untrusted redirect. A custom
        // per-connection verifier also checks the certificate's exact IP SAN.
        URL target=new URL("https://"+host+":"+port+path);
        HttpsURLConnection connection=(HttpsURLConnection)target.openConnection(Proxy.NO_PROXY);
        connection.setSSLSocketFactory(factory);
        connection.setHostnameVerifier((hostname,session)-> {
            if(!host.equals(hostname))return false;
            try {
                java.security.cert.Certificate[] certs=session.getPeerCertificates();
                if(certs.length!=1||!(certs[0] instanceof X509Certificate))return false;
                Collection<List<?>> names=((X509Certificate)certs[0]).getSubjectAlternativeNames();
                if(names==null)return false;
                for(List<?> name:names)
                    if(name.size()==2&&Integer.valueOf(7).equals(name.get(0))&&host.equals(name.get(1)))return true;
                return false;
            }catch(javax.net.ssl.SSLPeerUnverifiedException|CertificateException e){return false;}
        });
        connection.setInstanceFollowRedirects(false);
        connection.setUseCaches(false);
        connection.setConnectTimeout(4000);
        connection.setReadTimeout(10000);
        connection.setRequestMethod(method);
        connection.setRequestProperty("Cache-Control","no-store");
        return connection;
    }
    private static String json(HttpsURLConnection c) throws IOException {
        if(c.getResponseCode()!=200)throw new AuthorizationException();
        if(c.getContentType()==null||!c.getContentType().startsWith("application/json"))throw new IOException("Malformed secure LAN receipt");
        try(InputStream input=c.getInputStream();ByteArrayOutputStream out=new ByteArrayOutputStream()){
            byte[] b=new byte[256];for(int n;(n=input.read(b))!=-1;){if(out.size()+n>1024)throw new IOException("Oversized secure LAN receipt");out.write(b,0,n);}
            return new String(out.toByteArray(),StandardCharsets.US_ASCII);
        }
    }
    public static NativePinnedLanClient enroll(Ticket t) throws IOException,GeneralSecurityException {
        HttpsURLConnection c=null;
        try{
            SSLSocketFactory f=pinnedFactory(t.host,t.pin);
            c=connect(t.host,t.port,f,"POST","/v2/enroll");
            c.setRequestProperty("X-Dex-Device",t.device);
            c.setRequestProperty("X-Dex-Enroll",hex(t.token));
            var m=Pattern.compile("\\{\\\"id\\\":\\\"([a-f0-9]{32})\\\",\\\"key\\\":\\\"([a-f0-9]{64})\\\"\\}").matcher(json(c));
            if(!m.matches())throw new IOException("Malformed secure LAN receipt");
            return new NativePinnedLanClient(t,f,m.group(1),unhex(m.group(2)));
        }finally{if(c!=null)c.disconnect();t.close();}
    }
    /** Open a proven route. Response owns its socket. Caller must close it on session
     * change, UI stop, or network loss. A failed proof/pin is not retried as V1. */
    public Response get(String path) throws IOException {
        if(!LanV2Sessions.allowedPath(path))throw new IOException("Unapproved secure route");
        HttpsURLConnection challenge=connect(host,port,factory,"GET","/v2/challenge");
        String nonce;
        register(challenge);
        try{
            challenge.setRequestProperty("X-Dex-Id",id);challenge.setRequestProperty("X-Dex-Path",path);
            var m=Pattern.compile("\\{\\\"nonce\\\":\\\"([a-f0-9]{32})\\\"\\}").matcher(json(challenge));
            if(!m.matches())throw new IOException("Malformed secure challenge");
            nonce=m.group(1);
        }finally{unregister(challenge);}
        HttpsURLConnection response=connect(host,port,factory,"GET",path);
        register(response);
        try{
            String proof; synchronized(this){if(closed)throw new IOException("Secure session closed");proof=LanV2Sessions.proof(key,id,nonce,path);}
            response.setRequestProperty("X-Dex-Id",id);response.setRequestProperty("X-Dex-Nonce",nonce);response.setRequestProperty("X-Dex-Proof",proof);
            response.setReadTimeout("/v2/events".equals(path)?45000:10000);
            if(response.getResponseCode()!=200)throw new AuthorizationException();
            String expected=path.startsWith("/v2/audio/")?"audio/wav":"text/event-stream";
            if(response.getContentType()==null||!response.getContentType().startsWith(expected))throw new IOException("Unexpected secure response type");
            return new Response(response,response.getInputStream());
        }catch(IOException|RuntimeException e){unregister(response);throw e;}
    }
    private synchronized void register(HttpsURLConnection c) throws IOException {
        if(closed){c.disconnect();throw new IOException("Secure session closed");}open.add(c);
    }
    private synchronized void unregister(HttpsURLConnection c){open.remove(c);c.disconnect();}
    public final class Response implements AutoCloseable {
        private final HttpsURLConnection connection; private final InputStream input;
        private Response(HttpsURLConnection c,InputStream i){connection=c;input=i;}
        public InputStream stream(){return input;}
        @Override public void close(){unregister(connection);try{input.close();}catch(IOException ignored){}}
    }
    @Override public synchronized void close(){
        if(closed)return;closed=true;for(HttpsURLConnection c:open)c.disconnect();open.clear();Arrays.fill(key,(byte)0);
    }
    @Override public String toString(){return "Dex LAN secure session [redacted]";}
}
