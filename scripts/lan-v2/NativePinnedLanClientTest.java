// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;
import com.sun.net.httpserver.*;
import javax.net.ssl.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.*;
import java.security.cert.X509Certificate;
import java.util.*;
import java.util.concurrent.atomic.*;

public final class NativePinnedLanClientTest {
    private static int checks;
    private static void check(boolean b){if(!b)throw new AssertionError("secure native transport fixture failed #"+(checks+1));checks++;}
    private static void fail(IoCall c) throws Exception {try{c.run();throw new AssertionError("expected rejection");}catch(IOException expected){checks++;}}
    @FunctionalInterface interface IoCall{void run()throws Exception;}
    private static String hex(byte[] b){return HexFormat.of().formatHex(b);}
    private static void respond(HttpExchange x,int status,String type,String body)throws IOException{
        byte[] bytes=body.getBytes(StandardCharsets.US_ASCII);
        x.getResponseHeaders().set("Content-Type",type);x.sendResponseHeaders(status,bytes.length);
        try(OutputStream out=x.getResponseBody()){out.write(bytes);}
    }
    private static HttpsServer server(String host,Path p12,char[] password) throws Exception{
        KeyStore keys=KeyStore.getInstance("PKCS12");try(InputStream in=Files.newInputStream(p12)){keys.load(in,password);}
        KeyManagerFactory km=KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm());km.init(keys,password);
        SSLContext tls=SSLContext.getInstance("TLS");tls.init(km.getKeyManagers(),null,new SecureRandom());
        HttpsServer s=HttpsServer.create(new InetSocketAddress(host,0),16);s.setHttpsConfigurator(new HttpsConfigurator(tls));
        return s;
    }
    private static String pin(Path p12,char[] password)throws Exception{
        KeyStore keys=KeyStore.getInstance("PKCS12");try(InputStream in=Files.newInputStream(p12)){keys.load(in,password);}
        return hex(MessageDigest.getInstance("SHA-256").digest(keys.getCertificate("fixture").getEncoded()));
    }
    public static void main(String[] args)throws Exception{
        String host=args[0];Path valid=Path.of(args[1]),invalid=Path.of(args[2]);char[] password="disposable-fixture-2026".toCharArray();
        byte[] token=new byte[32],key=new byte[32];new SecureRandom().nextBytes(token);new SecureRandom().nextBytes(key);
        String device="0123456789abcdef0123456789abcdef",id="00112233445566778899aabbccddeeff";
        AtomicReference<String> pending=new AtomicReference<>();AtomicInteger requests=new AtomicInteger(),trap=new AtomicInteger();AtomicBoolean redirect=new AtomicBoolean();
        var globalFactory=HttpsURLConnection.getDefaultSSLSocketFactory();var globalVerifier=HttpsURLConnection.getDefaultHostnameVerifier();
        HttpsServer server=server(host,valid,password);
        server.createContext("/",x->{
            requests.incrementAndGet();String route=x.getRequestURI().getRawPath();Headers headers=x.getRequestHeaders();
            if(x.getRequestURI().getRawQuery()!=null){respond(x,403,"text/plain","");return;}
            if("/trap".equals(route)){trap.incrementAndGet();respond(x,200,"text/plain","bad");return;}
            if("/v2/enroll".equals(route)&&"POST".equals(x.getRequestMethod())&&device.equals(headers.getFirst("X-Dex-Device"))&&hex(token).equals(headers.getFirst("X-Dex-Enroll"))){
                respond(x,200,"application/json","{\"id\":\""+id+"\",\"key\":\""+hex(key)+"\"}");return;
            }
            if("/v2/challenge".equals(route)&&id.equals(headers.getFirst("X-Dex-Id"))&&LanV2Sessions.allowedPath(headers.getFirst("X-Dex-Path"))){
                byte[] nonce=new byte[16];new SecureRandom().nextBytes(nonce);String n=hex(nonce);pending.set(n);
                respond(x,200,"application/json","{\"nonce\":\""+n+"\"}");return;
            }
            String nonce=pending.getAndSet(null);
            if(nonce!=null&&id.equals(headers.getFirst("X-Dex-Id"))&&nonce.equals(headers.getFirst("X-Dex-Nonce"))&&
                LanV2Sessions.allowedPath(route)&&LanV2Sessions.proof(key,id,nonce,route).equals(headers.getFirst("X-Dex-Proof"))){
                if(redirect.get()){x.getResponseHeaders().set("Location","https://"+host+":"+server.getAddress().getPort()+"/trap");respond(x,302,"text/plain","");}
                else respond(x,200,route.startsWith("/v2/audio/")?"audio/wav":"text/event-stream","SYNTHETIC_OK");
                return;
            }
            respond(x,403,"text/plain","");
        });
        server.start();
        HttpsServer badName=server(host,invalid,password);
        badName.createContext("/",x->{trap.incrementAndGet();respond(x,200,"application/json","{}");});badName.start();
        try{
            int port=server.getAddress().getPort();
            fail(()->NativePinnedLanClient.enroll(new NativePinnedLanClient.Ticket(host,port,"0".repeat(64),device,token)));
            check(requests.get()==0);
            fail(()->NativePinnedLanClient.enroll(new NativePinnedLanClient.Ticket(host,badName.getAddress().getPort(),pin(invalid,password),device,token)));
            check(trap.get()==0);
            var ticket=new NativePinnedLanClient.Ticket(host,port,pin(valid,password),device,token);
            var client=NativePinnedLanClient.enroll(ticket);
            for(byte b:ticket.token)check(b==0);
            check(requests.get()==1);
            try(var response=client.get("/v2/events")){check(new String(response.stream().readAllBytes(),StandardCharsets.US_ASCII).equals("SYNTHETIC_OK"));}
            try(var response=client.get("/v2/audio/"+"a".repeat(32))){check(response.stream().read()==83);}
            fail(()->client.get("/events"));fail(()->client.get("/v2/events?q=1"));
            int before=requests.get();redirect.set(true);
            fail(()->client.get("/v2/latest"));check(requests.get()==before+2);check(trap.get()==0);
            client.close();fail(()->client.get("/v2/events"));
            check(globalFactory==HttpsURLConnection.getDefaultSSLSocketFactory());
            check(globalVerifier==HttpsURLConnection.getDefaultHostnameVerifier());
            System.out.println("PASS "+checks+" native TLS checks (actual HTTPS requests, synthetic server/certificates)");
        }finally{server.stop(0);badName.stop(0);Arrays.fill(token,(byte)0);Arrays.fill(key,(byte)0);Arrays.fill(password,'\0');}
    }
}
