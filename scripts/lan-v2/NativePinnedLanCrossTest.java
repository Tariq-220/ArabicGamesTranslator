// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.util.*;
import java.io.*;
import java.util.regex.Pattern;

public final class NativePinnedLanCrossTest {
    public static void main(String[] args)throws Exception {
        Path folder=Path.of(args[0]);var values=Files.readAllLines(folder.resolve("offer.txt"),StandardCharsets.US_ASCII);
        if(values.size()!=5)throw new AssertionError("invalid synthetic ticket");
        byte[] token=HexFormat.of().parseHex(values.get(4));
        var ticket=new NativePinnedLanClient.Ticket(values.get(0),Integer.parseInt(values.get(1)),values.get(2),values.get(3),token);
        Arrays.fill(token,(byte)0);
        try(var client=NativePinnedLanClient.enroll(ticket)){
            String audio=null;boolean actualCaption=false;
            try(var response=client.get("/v2/events");var reader=new BufferedReader(new InputStreamReader(response.stream(),StandardCharsets.UTF_8))){
                for(int n=0;n<80&&(!actualCaption||audio==null);n++){
                    String line=reader.readLine();if(line==null)throw new AssertionError("actual C# SSE closed early");
                    if(line.contains("CROSS_LANGUAGE_ACTUAL"))actualCaption=true;
                    var match=Pattern.compile("/v2/audio/[a-f0-9]{32}").matcher(line);if(match.find())audio=match.group();
                }
            }
            if(!actualCaption||audio==null)throw new AssertionError("actual C# caption/audio metadata absent");
            try(var response=client.get(audio)){
                if(!Arrays.equals(response.stream().readAllBytes(),new byte[]{0x41,0x42}))throw new AssertionError("actual C# audio mismatch");
            }
            try(var latest=client.get("/v2/latest")){if(!new String(latest.stream().readAllBytes(),StandardCharsets.UTF_8).contains("synthetic snapshot"))throw new AssertionError("actual C# latest mismatch");}
        }finally{Files.writeString(folder.resolve("stop"),"done",StandardCharsets.US_ASCII);}
        System.out.println("PASS actual C# TLS sender <-> native Java receiver: physical-ticket enrollment, proof, live SSE, opaque audio and latest");
    }
}
