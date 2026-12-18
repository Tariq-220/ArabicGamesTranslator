// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import java.util.function.Function;

/** Exact per-line fallback for changing combinations of already-known subtitles. */
final class SavedDialogueLines {
 private SavedDialogueLines(){}
 static String resolve(String source,Function<String,String> lookup){
  if(source==null||source.indexOf('\n')<0)return null;
  String[] lines=source.split("\n",-1);
  if(lines.length>4)return null;
  StringBuilder result=new StringBuilder();
  for(String line:lines){
   if(line.isBlank())return null;
   String known=lookup.apply(line.trim());
   if(known==null||known.isBlank()||known.indexOf('\n')>=0||known.indexOf('\r')>=0)return null;
   if(result.length()>0)result.append('\n');
   result.append(known.trim());
  }
  return result.toString();
 }
}
