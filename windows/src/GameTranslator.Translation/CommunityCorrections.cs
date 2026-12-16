// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;using System.Text.Json;using System.Text.RegularExpressions;
namespace GameTranslator.Translation;
/// <summary>Exact, game-scoped, reviewed corrections. Incoming reports never auto-train a model.</summary>
public static class CommunityCorrections {
 private static IReadOnlyList<ReviewedLanguage.Rule> rules=[];
 private const string Url="https://raw.githubusercontent.com/Tariq-220/ArabicGamesTranslator/main/community/reviewed-dialogue.json";
 private static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGames","Quality");
 private static readonly object Sync=new();private static Dictionary<string,string>? community,personal;private static bool refreshing;private static int revision;
 public static int CurrentRevision{get{lock(Sync){Initialize();return revision;}}}
 public static bool PublicEnabled{get=>!File.Exists(Path.Combine(Root,"disable-public-corrections"));set{Directory.CreateDirectory(Root);var file=Path.Combine(Root,"disable-public-corrections");if(value)File.Delete(file);else File.WriteAllText(file,"");}}
 public static bool Automatic {get=>!File.Exists(Path.Combine(Root,"disable-community-updates"));set{Directory.CreateDirectory(Root);if(value)File.Delete(Path.Combine(Root,"disable-community-updates"));else File.WriteAllText(Path.Combine(Root,"disable-community-updates"),"");}}
 internal static string GameKey(string game){var name=Regex.Replace(game.Trim().ToLowerInvariant(),@"\s+"," ");return DialogueProfile.Rdr2(game)?"rdr2":name is "gta6" or "gta 6" or "gta vi" or "grand theft auto 6" or "grand theft auto6"?"grand theft auto vi":name;}
 private static string Key(string game,string text)=>GameKey(game)+"\n"+Regex.Replace(text.Replace('\u2019','\''),@"\s+"," ").Trim().ToLowerInvariant();
 public static Dictionary<string,string> Parse(string json){using var doc=JsonDocument.Parse(json);var root=doc.RootElement;if(root.GetProperty("format").GetString()!="arabic-games-reviewed-v1"||root.GetProperty("source").GetString()!="en"||root.GetProperty("target").GetString()!="ar")throw new InvalidDataException("Invalid correction pack.");var entries=root.GetProperty("entries");if(entries.GetArrayLength()>10000)throw new InvalidDataException("Too many corrections.");var output=new Dictionary<string,string>();foreach(var e in entries.EnumerateArray()){string game=e.GetProperty("game").GetString()!,source=e.GetProperty("source").GetString()!,arabic=e.GetProperty("arabic").GetString()!;if(!e.GetProperty("reviewed").GetBoolean()||string.IsNullOrWhiteSpace(game)||game.Length>200||string.IsNullOrWhiteSpace(source)||source.Length>2000||string.IsNullOrWhiteSpace(arabic)||arabic.Length>3000)throw new InvalidDataException("Unreviewed or invalid correction.");var key=Key(game,source);if(output.TryGetValue(key,out var previous)&&previous!=arabic)throw new InvalidDataException("Conflicting correction.");output[key]=arabic;}ReviewedLanguage.Parse(json);return output;}
 public static int RevisionOf(string json){using var doc=JsonDocument.Parse(json);return doc.RootElement.TryGetProperty("revision",out var value)&&value.TryGetInt32(out var number)&&number>=0?number:0;}
 public static bool IsCurrentRevision(int candidate,int current)=>candidate>=current;
 private static void Initialize(){if(community!=null)return;community=[];personal=[];
  try{using var stream=typeof(CommunityCorrections).Assembly.GetManifestResourceStream("reviewed-dialogue.json");if(stream!=null){var json=new StreamReader(stream).ReadToEnd();community=Parse(json);rules=ReviewedLanguage.Parse(json);revision=RevisionOf(json);}}catch{}
  try{var cache=Path.Combine(Root,"community-reviewed.json");if(File.Exists(cache)&&new FileInfo(cache).Length<=1_000_000){var json=File.ReadAllText(cache);var parsed=Parse(json);if(IsCurrentRevision(RevisionOf(json),revision)){community=parsed;rules=ReviewedLanguage.Parse(json);revision=RevisionOf(json);}}}catch{}
  try{var path=Path.Combine(Root,"personal-reviewed.json");if(File.Exists(path)&&new FileInfo(path).Length<=2_000_000)personal=NormalizePersonal(JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(path))??[]);}catch{}}
 public static Dictionary<string,string> NormalizePersonal(Dictionary<string,string> saved){var result=new Dictionary<string,string>();foreach(var pair in saved){var split=pair.Key.IndexOf('\n');if(split>0)result[Key(pair.Key[..split],pair.Key[(split+1)..])]=pair.Value;}return result;}
 public static string Hints(string game,string source){lock(Sync){Initialize();if(!PublicEnabled)return "";return ReviewedLanguage.Hints(rules,game,source);}}
 public static string Improve(string game,string source,string arabic){lock(Sync){Initialize();if(!PublicEnabled)return arabic;return ReviewedLanguage.Apply(rules,game,source,arabic);}}
 public static string? FindPersonal(string game,string source){lock(Sync){Initialize();return personal!.GetValueOrDefault(Key(game,source));}}
 public static string? Find(string game,string source){lock(Sync){Initialize();var key=Key(game,source);return personal!.GetValueOrDefault(key)??(PublicEnabled?community!.GetValueOrDefault(key):null);}}
 public static void SavePersonal(string game,string source,string arabic){if(string.IsNullOrWhiteSpace(game)||game.Length>200||string.IsNullOrWhiteSpace(source)||source.Length>2000||string.IsNullOrWhiteSpace(arabic)||arabic.Length>3000)throw new ArgumentException("Invalid correction.");lock(Sync){Initialize();personal![Key(game,source)]=arabic.Trim();Directory.CreateDirectory(Root);var path=Path.Combine(Root,"personal-reviewed.json");File.WriteAllText(path+".tmp",JsonSerializer.Serialize(personal));File.Move(path+".tmp",path,true);}}
 public static string ExportReviewedPhonePack(string game){
  lock(Sync){
   Initialize();
   var prefix=GameKey(game)+"\n";
   var lines=personal!.Where(entry=>entry.Key.StartsWith(prefix,StringComparison.Ordinal))
       .ToDictionary(entry=>entry.Key[prefix.Length..],entry=>entry.Value);
   if(lines.Count==0)throw new InvalidOperationException("No reviewed translations.");
   return JsonSerializer.Serialize(new{format="arabic-games-pack-v1",game,source="en",target="ar",reviewed_only=true,lines});
  }
 }
 public static int ImportReviewedPhonePack(string json){
  using var document=JsonDocument.Parse(json);
  var root=document.RootElement;
  if(root.GetProperty("format").GetString()!="arabic-games-pack-v1"||
     root.GetProperty("source").GetString()!="en"||root.GetProperty("target").GetString()!="ar"||
     !root.GetProperty("reviewed_only").GetBoolean())throw new InvalidDataException("Expected reviewed phone pack.");
  var game=root.GetProperty("game").GetString();
  if(string.IsNullOrWhiteSpace(game)||game.Length>200)throw new InvalidDataException("Invalid game.");
  var additions=new Dictionary<string,string>();
  foreach(var entry in root.GetProperty("lines").EnumerateObject()){
   var value=entry.Value.GetString();
   if(string.IsNullOrWhiteSpace(entry.Name)||entry.Name.Length>2000||
      string.IsNullOrWhiteSpace(value)||value.Length>3000||additions.Count>=10000)
    throw new InvalidDataException("Invalid reviewed translation.");
   additions.Add(Key(game,entry.Name),value.Trim());
  }
  lock(Sync){
   Initialize();
   var merged=new Dictionary<string,string>(personal!);
   int added=0;
   foreach(var pair in additions)if(merged.TryAdd(pair.Key,pair.Value))added++;
   if(added==0)return 0;
   Directory.CreateDirectory(Root);
   var path=Path.Combine(Root,"personal-reviewed.json");
   var data=JsonSerializer.SerializeToUtf8Bytes(merged);
   if(data.Length>2_000_000)throw new InvalidDataException("Reviewed translations are too large.");
   File.WriteAllBytes(path+".tmp",data);
   File.Move(path+".tmp",path,true);
   personal=merged;
   return added;
  }
 }
 public static async Task<string> RefreshAsync(bool force=false){lock(Sync){Initialize();if(refreshing)return "تحديث التصحيحات جارٍ.";if(!force&&!Automatic)return "التحديث التلقائي متوقف.";var file=Path.Combine(Root,"community-reviewed.json");if(!force&&File.Exists(file)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(file)<TimeSpan.FromHours(12))return "التصحيحات محدثة.";refreshing=true;}
  try{using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(20)};http.DefaultRequestHeaders.UserAgent.ParseAdd("ArabicGames-Reviewed/1");using var response=await http.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);if(response.StatusCode!=HttpStatusCode.OK)return "تعذر تحديث التصحيحات: HTTP "+(int)response.StatusCode;await using var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);using var memory=new MemoryStream();var buffer=new byte[8192];int n;while((n=await input.ReadAsync(buffer).ConfigureAwait(false))>0){if(memory.Length+n>1_000_000)throw new InvalidDataException();memory.Write(buffer,0,n);}var json=System.Text.Encoding.UTF8.GetString(memory.ToArray());var updated=Parse(json);lock(Sync){if(!IsCurrentRevision(RevisionOf(json),revision))return "التصحيحات الموجودة أحدث من الخادم.";}Directory.CreateDirectory(Root);var path=Path.Combine(Root,"community-reviewed.json");await File.WriteAllTextAsync(path+".tmp",json).ConfigureAwait(false);File.Move(path+".tmp",path,true);lock(Sync){community=updated;rules=ReviewedLanguage.Parse(json);revision=RevisionOf(json);}return "تم تحديث التصحيحات المراجعة: "+updated.Count+" سطرًا. ستُستخدم قبل المحرك.";}catch{return "تعذر التنزيل؛ التصحيحات الموجودة محفوظة وتعمل.";}finally{lock(Sync)refreshing=false;}
 }
}
