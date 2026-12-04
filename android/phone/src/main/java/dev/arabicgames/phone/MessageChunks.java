// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import java.util.*;
/** Sentence transport preserves every word in a large bubble; no fixed-length truncation. */
final class MessageChunks{
 static List<String> split(String source){List<String> out=new ArrayList<>();String pending="";for(String sentence:source.trim().split("(?<=[.!?])\\s+")){for(String word:sentence.split("\\s+")){if(!pending.isEmpty()&&pending.length()+word.length()+1>800){out.add(pending);pending="";}pending+=(pending.isEmpty()?"":" ")+word;}if(!pending.isEmpty()){out.add(pending);pending="";}}return out;}
}
