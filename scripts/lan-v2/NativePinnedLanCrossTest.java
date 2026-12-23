// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.util.*;
import java.io.*;
import java.util.regex.Pattern;

public final class NativePinnedLanCrossTest {
    public static void main(String[] args)throws Exception {
        Path folder=Path.of(args[0]);String localCode=Files.readString(folder.resolve("offer.txt"),StandardCharsets.US_ASCII);
        var ticket=NativePinnedLanClient.Ticket.parse(localCode);
        if(!localCode.matches("DEX2-[A-Za-z0-9_-]{115}"))throw new AssertionError("noncanonical local ticket");
        for(String invalid:new String[]{localCode+"=",localCode.substring(0,localCode.length()-1),"http://"+localCode}){
            try{NativePinnedLanClient.Ticket.parse(invalid);throw new AssertionError("accepted malformed local ticket");}catch(IllegalArgumentException expected){}
        }
        try(var client=NativePinnedLanClient.enroll(ticket)){
            String audio=null;boolean actualCaption=false;
            try(var response=client.get("/v2/events")){
                var reader=new SecureSseReader(response.stream());
                for(int n=0;n<80&&(!actualCaption||audio==null);n++){
                    var event=reader.next();if(event==null)throw new AssertionError("actual C# SSE closed early");
                    if("subtitle".equals(event.name)&&event.data.contains("CROSS_LANGUAGE_ACTUAL"))actualCaption=true;
                    var match=Pattern.compile("/v2/audio/[a-f0-9]{32}").matcher(event.data);if("speech".equals(event.name)&&match.find())audio=match.group();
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
