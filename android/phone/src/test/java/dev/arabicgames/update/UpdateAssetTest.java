package dev.arabicgames.update;
import org.json.*;import org.junit.*;import static org.junit.Assert.*;
public class UpdateAssetTest {
 private JSONObject asset(String name)throws Exception{return new JSONObject().put("name",name).put("digest","sha256:"+"a".repeat(64)).put("size",123).put("browser_download_url","https://github.com/"+UpdateActivity.REPOSITORY+"/releases/download/v0.4.15/"+name);}
 private JSONArray releases(JSONObject...assets)throws Exception{JSONArray a=new JSONArray();for(JSONObject v:assets)a.put(v);return new JSONArray().put(new JSONObject().put("tag_name","v0.4.15").put("assets",a));}
 @Test public void choosesOnlyNewerOwnPlatform()throws Exception{JSONArray all=releases(asset("ArabicGames-Phone-0.4.7-arm64.apk"),asset("ArabicGames-TV-0.3.5.apk"));assertEquals("0.4.7",UpdateActivity.choose(all,"Phone","0.4.6").version);assertEquals("0.3.5",UpdateActivity.choose(all,"TV","0.3.4").version);assertNull(UpdateActivity.choose(all,"Phone","0.4.7"));}
 @Test public void rejectsTamperedOriginsAndMissingDigest()throws Exception{JSONObject a=asset("ArabicGames-Phone-0.4.7-arm64.apk");a.put("browser_download_url","https://evil.example/update.apk");assertThrows(Exception.class,()->UpdateActivity.choose(releases(a),"Phone","0.4.6"));a.put("browser_download_url","https://github.com/"+UpdateActivity.REPOSITORY+"/releases/download/v0.4.15/"+a.getString("name")).remove("digest");assertThrows(Exception.class,()->UpdateActivity.choose(releases(a),"Phone","0.4.6"));}
 @Test public void previewTracksKeepPhoneTvAndStableAssetsSeparate()throws Exception{
  JSONArray available=releases(asset("Dex-Phone-0.5.16-Preview-arm64.apk"),asset("Dex-TV-0.4.18-Preview.apk"),asset("ArabicGames-TV-0.4.18.apk"));
  available.getJSONObject(0).put("prerelease",true);
  assertEquals("PhonePreview",UpdateActivity.platformFlavor("dev.arabicgames.phone.preview"));
  assertEquals("TVPreview",UpdateActivity.platformFlavor("dev.arabicgames.tv.preview"));
  assertEquals("0.5.16",UpdateActivity.choose(available,"PhonePreview","0.5.15").version);
  assertEquals("0.4.18",UpdateActivity.choose(available,"TVPreview","0.4.17").version);
  assertNull(UpdateActivity.choose(available,"TV","0.4.17"));
  available.getJSONObject(0).put("prerelease",false);
  assertNull(UpdateActivity.choose(available,"PhonePreview","0.5.15"));
  assertEquals("0.4.18",UpdateActivity.choose(available,"TV","0.4.17").version);
 }
 @Test public void restoreBuildsStayOutOfAutomaticUpdatesAndRequireAnOlderTarget()throws Exception{
  JSONArray available=releases(asset("Dex-Phone-0.5.33-Restore-0.5.31-Preview-arm64.apk"),
      asset("Dex-TV-0.4.22-Restore-0.4.20-Preview.apk"));
  available.getJSONObject(0).put("prerelease",true);
  assertNull(UpdateActivity.choose(available,"PhonePreview","0.5.32"));
  assertNull(UpdateActivity.choose(available,"PhonePreview","0.5.31",true));
  assertEquals("0.5.31",UpdateActivity.choose(available,"PhonePreview","0.5.32",true).restores);
  assertEquals("0.4.20",UpdateActivity.choose(available,"TVPreview","0.4.21",true).restores);
  assertNull(UpdateActivity.choose(available,"Phone","0.5.32",true));
 }
}
