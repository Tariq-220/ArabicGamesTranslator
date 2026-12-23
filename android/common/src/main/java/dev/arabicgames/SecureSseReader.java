// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;
import java.io.*;
import java.nio.charset.StandardCharsets;

/** Bounded native event parser used by the TV secure connection. No WebView,
 * URL or fallback decisions. The caller owns/ closes the underlying response. */
public final class SecureSseReader {
    private static final int MAX=512*1024;
    private final BufferedReader input;
    public static final class Event {
        public final String name,data;
        Event(String name,String data){this.name=name;this.data=data;}
    }
    public SecureSseReader(InputStream input){this.input=new BufferedReader(new InputStreamReader(input,StandardCharsets.UTF_8));}
    private String line() throws IOException {
        StringBuilder b=new StringBuilder();
        for(int c;(c=input.read())!=-1;){
            if(c=='\n'){int n=b.length();if(n>0&&b.charAt(n-1)=='\r')b.setLength(n-1);return b.toString();}
            if(b.length()>=MAX)throw new IOException("Secure event too large");
            b.append((char)c);
        }
        return b.length()==0?null:b.toString();
    }
    public Event next() throws IOException {
        String name="";StringBuilder data=new StringBuilder();
        for(String line;(line=line())!=null;){
            if(line.isEmpty()){
                if(!name.isEmpty()&&data.length()>0)return new Event(name,data.toString());
                name="";data.setLength(0);continue;
            }
            if(line.startsWith(":"))continue;
            if(line.startsWith("event: ")){
                name=line.substring(7);if(!name.matches("[a-z-]{1,32}"))throw new IOException("Invalid secure event name");
            }else if(line.startsWith("data: ")){
                if(data.length()+line.length()>MAX)throw new IOException("Secure event too large");
                if(data.length()>0)data.append('\n');data.append(line.substring(6));
            }
        }
        return null; // incomplete trailing SSE data is intentionally not delivered
    }
}
