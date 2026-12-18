// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import static org.junit.Assert.*;
import java.io.ByteArrayOutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardOpenOption;
import java.nio.file.attribute.FileTime;
import java.util.Map;
import org.json.JSONObject;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

public class SessionArchiveTest {
 @Rule public TemporaryFolder temporary=new TemporaryFolder();
 private static String row(String english,String arabic)throws Exception{
  return new JSONObject().put("id",1).put("game","Grand Theft Auto VI").put("mode","subtitles")
       .put("source",english).put("arabic",arabic).put("engine","DeepL").toString();
 }
 @Test public void exportSeparatesSessionsAndTrimsOnlyAnUnfinishedLine()throws Exception{
  var dir=temporary.newFolder();
  var archive=new DialogueSessionArchive(dir);
  String first=DialogueSessionArchive.sessionName(), second=DialogueSessionArchive.sessionName();
  archive.append(first,row("First thing.","أول أمر."));
  archive.append(first,row("Second thing.","ثاني أمر."));
  archive.append(second,row("New session.","جلسة جديدة."));
  Files.write(dir.toPath().resolve(first),"{\"partial\":".getBytes(StandardCharsets.UTF_8),StandardOpenOption.APPEND);
  // Reopening the app does not flatten the archived sessions.
  archive=new DialogueSessionArchive(dir);
  assertEquals(2,archive.list().length);
  var out=new ByteArrayOutputStream();archive.copy(first,out);
  String content=out.toString(StandardCharsets.UTF_8);
  assertEquals(2,content.lines().count());
  assertFalse(content.contains("partial"));assertFalse(content.contains("New session"));
  var target=new DialogueStore(temporary.newFile("history.json"));
  assertEquals(2,target.importComparisonHistory(new java.io.BufferedReader(new java.io.StringReader(content))));
  assertEquals("ثاني أمر.",target.remembered("GTA VI","Second thing."));
 }
 @Test public void storageIsBoundedAndCannotExportUnrelatedFiles()throws Exception{
  var dir=temporary.newFolder();
  var archive=new DialogueSessionArchive(dir,2,300);
  var unrelated=dir.toPath().resolve("notes.txt");Files.write(unrelated,"unchanged".getBytes(StandardCharsets.UTF_8));
  String first="dex-session-1-ffffffff.jsonl",second="dex-session-2-ffffffff.jsonl",third="dex-session-3-ffffffff.jsonl";
  archive.append(first,row("One thing.","الأول."));
  Files.setLastModifiedTime(dir.toPath().resolve(first),FileTime.fromMillis(1));
  archive.append(second,row("Two things.","الثاني."));
  archive.append(third,row("Three things.","الثالث."));
  assertEquals(2,archive.list().length);assertFalse(Files.exists(dir.toPath().resolve(first)));
  long before=Files.size(dir.toPath().resolve(third));
  archive.append(third,row("x".repeat(300),"رابع."));
  assertEquals(before,Files.size(dir.toPath().resolve(third)));
  try{archive.copy("../notes.txt",new ByteArrayOutputStream());fail("Only archives are exportable");}
  catch(java.io.IOException expected){}
  archive.clear();assertEquals(0,archive.list().length);assertEquals("unchanged",new String(Files.readAllBytes(unrelated),StandardCharsets.UTF_8));
 }
 @Test public void allKnownLinesAreReusedInOrderAndNoPartialDialogueIsReturned(){
  var saved=Map.of("Jason: Let's go.","جيسون: لنذهب.","Lucia: Right now.","لوسيا: الآن.");
  assertEquals("جيسون: لنذهب.\nلوسيا: الآن.",SavedDialogueLines.resolve("Jason: Let's go.\nLucia: Right now.",saved::get));
  assertNull(SavedDialogueLines.resolve("Jason: Let's go.\nSomething new.",saved::get));
  assertNull(SavedDialogueLines.resolve("Jason: Let's go.",saved::get));
 }
 @Test public void failedJournalRepairedAtCheckpointWithoutExportOrImport()throws Exception{
  var root=temporary.newFolder().toPath().resolve("late-folder");
  var file=root.resolve("memory.jsonl").toFile();
  var memory=new DialogueMemory(file,Runnable::run);
  memory.remember("Grand Theft Auto VI","First line.","السطر الأول.");
  assertFalse(file.exists());
  Files.createDirectories(root);memory.checkpoint();
  assertEquals("السطر الأول.",new DialogueMemory(file,Runnable::run).get("GTA VI","First line."));
 }
}
