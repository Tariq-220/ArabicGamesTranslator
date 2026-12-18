// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import java.io.File;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardOpenOption;
import java.util.Arrays;
import java.util.Comparator;
import java.util.UUID;

/** Optional private, importable archive. It is not the live translation memory. */
final class DialogueSessionArchive {
 static final int MAX_SESSIONS=12, MAX_BYTES=4*1024*1024;
 private final File directory;
 private final int limit,byteLimit;
 DialogueSessionArchive(File directory){this(directory,MAX_SESSIONS,MAX_BYTES);}
 DialogueSessionArchive(File directory,int limit,int byteLimit){
  this.directory=directory;this.limit=limit;this.byteLimit=byteLimit;
 }
 static String sessionName(){
  return "dex-session-"+System.currentTimeMillis()+"-"+UUID.randomUUID().toString().substring(0,8)+".jsonl";
 }
 private static boolean valid(String name){
  return name!=null&&name.matches("dex-session-[0-9]{1,19}-[a-f0-9]{8}\\.jsonl");
 }
 synchronized void append(String name,String json)throws IOException{
  if(!valid(name)||json.isBlank()||json.indexOf('\n')>=0||json.indexOf('\r')>=0)return;
  byte[] bytes=(json+"\n").getBytes(StandardCharsets.UTF_8);
  File out=new File(directory,name);
  long size=out.length();
  if(size+bytes.length>byteLimit)return;
  if(size==0)Files.createDirectories(directory.toPath());
  Files.write(out.toPath(),bytes,StandardOpenOption.CREATE,StandardOpenOption.APPEND);
  if(size>0)return;
  File[] archives=list();
  for(int i=limit;i<archives.length;i++)Files.deleteIfExists(archives[i].toPath());
 }
 synchronized File[] list(){
  File[] files=directory.listFiles(file->file.isFile()&&valid(file.getName())&&file.length()>0);
  if(files==null)return new File[0];
  Arrays.sort(files,Comparator.comparingLong(File::lastModified).reversed().thenComparing(File::getName,Comparator.reverseOrder()));
  return files;
 }
 void copy(String name,OutputStream output)throws IOException{
  if(!valid(name)||output==null)throw new IOException("Invalid archive");
  byte[] bytes;
  synchronized(this){
   File source=new File(directory,name);
   if(!source.isFile()||source.length()==0||source.length()>byteLimit)throw new IOException("Archive unavailable");
   bytes=Files.readAllBytes(source.toPath());
  }
  // Only copy the completed prefix; a killed process may leave a partial last line.
  int end=bytes.length;
  while(end>0&&bytes[end-1]!='\n')end--;
  if(end==0)throw new IOException("Empty archive");
  output.write(bytes,0,end);
 }
 synchronized void clear()throws IOException{
  // Include interrupted empty writes, but leave unrelated app files alone.
  File[] files=directory.listFiles(file->file.isFile()&&valid(file.getName()));
  if(files!=null)for(File file:files)Files.deleteIfExists(file.toPath());
 }
}
