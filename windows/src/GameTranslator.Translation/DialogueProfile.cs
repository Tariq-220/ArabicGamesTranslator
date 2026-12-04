// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
using GameTranslator.Core;
namespace GameTranslator.Translation;
/// <summary>Conservative RDR2-only corrections reviewed from the supplied comparison log.</summary>
public static class DialogueProfile {
 public static bool IsInterfaceText(string text)=>Regex.IsMatch(text,@"^(?:Privacy & Cookies|Turn (?:Right|Left)|[0-9]+\s*(?:ft|m|km|mi))$",RegexOptions.IgnoreCase)||Regex.IsMatch(text,@"SessionState|\bStreaming[.,]?\s+Reason\b|^Ready\s+.{0,12}[{|=]|^ms\s|^Comparison\s*[-–]|^Compa\s+iso\s*[-–]",RegexOptions.IgnoreCase)
  ||(!Regex.IsMatch(text,@"[.!?]")&&Regex.IsMatch(text,@"^PHOTO\b",RegexOptions.IgnoreCase)&&Regex.IsMatch(text,@"\b(?:SELECT|BACK|BACH|MODE)\b",RegexOptions.IgnoreCase))
  ||Regex.IsMatch(text,@"^(?:[O0]\s+)?(?:RETRY\s*CHECKPOINT|CANCEL MISSION)(?:\s+[O0])?(?:\s+CANCEL MISSION\s*[O0]?)?$",RegexOptions.IgnoreCase);

 public static bool IsCaptureChrome(string text)=>text.Contains("سجّل الدخول في صفحة Microsoft",StringComparison.OrdinalIgnoreCase)||text.Contains("اترك نافذة البث مفتوحة",StringComparison.OrdinalIgnoreCase)||text.StartsWith("Sign in to your Microsoft account",StringComparison.OrdinalIgnoreCase);
 private static bool KnownHud(string text)=>Regex.IsMatch(text.Trim(),@"^(?:PHOTO (?:STUDIO|MODE)(?: [A-Z])? SELECT.*|(?:PRESS\s*[A-Z]|HOLD(?: [A-Z])? AND PRESS\s*[A-Z])\s*TO (?:FIGHT|HEAL)|GIRARDI ES9|MILITARY PISTOL|DAMAGE|ACCURACY|HANDLING|RANGE|HAT|W-14 RIFLE|LT|RT|[!|0-9 ]+)$",RegexOptions.IgnoreCase);
 public static bool Rdr2(string game)=>game.Trim().Equals("RDR2",StringComparison.OrdinalIgnoreCase)||game.Trim().Equals("Red Dead Redemption 2",StringComparison.OrdinalIgnoreCase);
 public static Reading DialogueOnly(Reading reading,TextBox area,string game){
  reading=new Reading(reading.Lines.Select(line=>line with{Text=ArabicGameNames.NormalizeSpeakerLabels(line.Text)}).Where(line=>!IsInterfaceText(line.Text)&&!IsCaptureChrome(line.Text)&&!KnownHud(line.Text)));
  if(Regex.IsMatch(game.Trim(),@"^(?:GTA\s*(?:6|VI)|Grand Theft Auto VI)$",RegexOptions.IgnoreCase)){
   // Classify the complete subtitle block, not each row: a short wrapped row or a
   // detached coloured speaker at the edge still belongs to its central dialogue.
   var block=SpeakerMerge.AttachStandaloneLabels(reading).WithoutButtonPrompts().WithoutOcrNoise().SubtitleBlock(area,preferNamed:true);
   if(block.Box is {} local){var box=local.PlacedIn(area);if((box.Left+box.Right)/2 is <.24 or >.76)return Reading.Empty;}
   return block;
  }
  if(!Rdr2(game))return reading;
  return new Reading(reading.Lines.Where(line=>{
   if(line.Box is not {} relative)return true;
   var box=relative.PlacedIn(area);
   if((box.Left+box.Right)/2<.70)return true;
   var words=Regex.Matches(line.Text,"[A-Za-z]+").Select(m=>m.Value.ToLowerInvariant()).ToArray();
   var prompts=new HashSet<string>{"greet","antagonize","rob","a","b","x","y","lb","rb","lt","rt"};
   // Only the known interaction labels at the right edge; dialogue containing these words survives.
   return !words.Any(w=>w is "greet" or "antagonize" or "rob")||!words.All(prompts.Contains);
  }));
 }
 public static string DialogueSource(string text,string game){
  var letters=text.Where(char.IsLetter).ToArray();var symbols=text.Count(c=>!char.IsWhiteSpace(c)&&!char.IsLetterOrDigit(c)&&!".,!?':;—-’…\"".Contains(c));
  if(System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:[A-Za-z]\d|\d[A-Za-z])")&&letters.Any(c=>c>127))return "";
  if(letters.Length>0&&(letters.Count(c=>c is >= 'A' and <= 'Z' or >= 'a' and <= 'z')<letters.Length*.8||symbols>Math.Max(2,text.Length*.15)))return "";
  return English(text,game);
 }
 public static string English(string text,string game){
  // A recurring HUD artifact in recorded OCR has no English word, several accented
  // glyphs and punctuation embedded between letters. Keep accented dialogue and names.
  if(!Regex.IsMatch(text,@"[A-Za-z]{2}")&&text.Count(c=>char.IsLetter(c)&&c>127)>=2&&Regex.IsMatch(text,@"\p{L}[._-]\p{L}"))return "";
  text=DialogueOcrArtifacts.Clean(AuxiliaryReadingEvidence.CleanOcrTail(ArabicGameNames.NormalizeSpeakerLabels(text)));
  text=Regex.Replace(text,@"\byo{2,}\b","Hey",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  // Complete two-word utterance observed alternating during a fade. Do not
  // rewrite the same words inside longer sentences or discard a question.
  if(Regex.IsMatch(game.Trim(),@"^(?:GTA\s*(?:6|VI)|Grand Theft Auto VI)$",RegexOptions.IgnoreCase)){
   // Exact trailing-glyph readings recorded in 0.5.17; never strip letters
   // generally from words, names, numbers, or a different sentence.
   text=Regex.Replace(text,@"\bfull decentralizationv\b","full decentralization",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   text=Regex.Replace(text,@"\bprincipal agentsr\b","principal agents",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   var(label,body)=CaptionAppearance.SplitSpeaker(text);
   if(Regex.IsMatch(body.Trim(),@"^(?:OkaL|Okaym|Okay)[\s,.;:]+(?:Shit|Shi€)[\s!.;:]*$",RegexOptions.IgnoreCase))text=(label.Length>0?label+" ":"")+"Okay. Shit.";
  }
  text=Regex.Replace(text,@"(?m)(?<=[.!?])\s+[B-HJ-Zb-z](?:\s*[•|_\-]+)?\s*$", "");
  if(!Rdr2(game))return text;
  var fixes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){["Itrank you..."]="Thank you...",["VII hold them off."]="I'll hold them off.",["rm coming with you."]="I'm coming with you.",["1 did."]="I did.",["1 do."]="I do."};
  if(fixes.TryGetValue(text.Trim(),out var value))return value;
  text=Regex.Replace(text,@"(?<=[A-Za-z])•(?=[A-Za-z])", "'");
  text=Regex.Replace(text,@"(?<=[A-Za-z.!?])„", "");
  return Regex.Replace(text,@"\bAnhur\b","Arthur");
 }
 public static string? Reviewed(string source,string game) {
  if(!Rdr2(game))return null;
  // These are explicitly reviewed phrases, not claims of improved model inference.
  var phrases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
   ["Mount your horse"]="اركب حصانك.",
   ["Here, be careful with the china, sir..."]="انتبه إلى الأواني الخزفية يا سيدي...",
   ["they are philistines in that area..."]="إنهم يفتقرون إلى الذوق في هذا المجال...",
   ["right now I have a couple of commissions."]="لدي حاليًا طلبان لتنفيذ أعمال فنية.",
   ["I need at least fifteen egret plumes..."]="أحتاج إلى خمس عشرة ريشة على الأقل من طائر البلشون...",
   ["fifteen assorted orchids."]="خمس عشرة زهرة أوركيد متنوعة.",
   ["I told you you two would get on."]="قلت لك إنكما ستنسجمان.",
   ["Swanson, well, Swanson's actually gone and cleaned up his act."]="أما سوانسون فقد أصلح حاله فعلًا."
  };
  return phrases.GetValueOrDefault(source.Trim());
 }
 public static string Arabic(string source,string arabic,string game){
  if(!Rdr2(game))return arabic;
  if(Regex.IsMatch(source,@"\bDutch\b",RegexOptions.IgnoreCase)&&!Regex.IsMatch(source,@"\b(?:speak|speaking|learn|learning)\s+(?:some\s+)?Dutch\b|\bthe Dutch\b|\bDutch language\b",RegexOptions.IgnoreCase)) {
   arabic=Regex.Replace(arabic,@"للهولندي(?:ة)?","لداتش");
   arabic=Regex.Replace(arabic,@"الهولندي(?:ة)?","داتش");
  }
  if(Regex.IsMatch(source,@"\bArthur\b"))arabic=arabic.Replace("آرثر","آرثر").Replace("آرتر","آرثر");
  if(source.Contains("Copperhead Landing",StringComparison.OrdinalIgnoreCase))arabic=arabic.Replace("Copperhead الهبوط","كوبرهيد لاندينغ").Replace("كوبرهيد الهبوط","كوبرهيد لاندينغ");
  return arabic;
 }
}
public sealed class ProfileTranslator(ITextTranslator inner,string game,Action<string,string>? rejected=null,bool validateArabic=true,bool joinLines=true):ITextTranslator,IRejectedTranslationDiagnostics {
 private readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> rejectedOutputs=new(StringComparer.Ordinal);
 public string? RejectedOutput(string source)=>rejectedOutputs.GetValueOrDefault(source);
 private void NoteRejected(string source,string output){if(rejectedOutputs.Count>=128)rejectedOutputs.Clear();rejectedOutputs[source]=output[..Math.Min(4000,output.Length)];rejected?.Invoke(source,output);}
 private string rejectedSource="";private DateTimeOffset retryAfter;
 private string MapWording(string source,string value){if(source.Contains("Loan store",StringComparison.OrdinalIgnoreCase))value=value.Replace("متجر قروض","محل رهونات").Replace("متجر القروض","محل الرهونات").Replace("مميزة في الموقع","معلّمة في الموقع");return value;}
 private string Styled(string source,string translated){if(!StyledAreaText.IsStyled(source))return translated;translated=StyledAreaText.RestoreSourceIcons(source,translated);var plain=StyledAreaText.Plain(source);try{return StyledAreaText.MapText(translated,t=>MapWording(plain,ArabicRegister.Normalize(ArabicGameNames.Localize(plain,t))).Replace("المركبات المجنزرة",plain.Contains("tracked vehicles",StringComparison.OrdinalIgnoreCase)?"المركبات المتعقبة":"المركبات المجنزرة"));}catch{return "";}}
 public async Task<string> TranslateAsync(string text,CancellationToken token=default){
  if(validateArabic&&text==rejectedSource&&DateTimeOffset.UtcNow<retryAfter)throw new TranslatorException(TranslatorStatus.OutputRejected);
  if(StyledAreaText.IsStyled(text)){var styled=Styled(text,await inner.TranslateAsync(text,token));if(validateArabic&&!ArabicOutputQuality.Accepts(text,styled)){NoteRejected(text,styled);throw new TranslatorException(TranslatorStatus.OutputRejected);}return styled;}
  var original=DialogueProfile.Arabic(text,await inner.TranslateAsync(joinLines?ArabicOutputQuality.DialogueInput(text):text,token),game);
  var result=CommunityCorrections.Improve(game,text,original);if(validateArabic&&ArabicRegister.NeedsRephrase(text,result)&&!ArabicRegister.NeedsRephrase(text,original))result=original;
  if(validateArabic)result=ArabicRepetition.Normalize(text,ArabicRegister.Normalize(ArabicGameNames.Localize(text,result)));
  if(validateArabic&&!ArabicOutputQuality.Accepts(text,result)){rejectedSource=text;retryAfter=DateTimeOffset.UtcNow.AddSeconds(3);NoteRejected(text,result);throw new TranslatorException(TranslatorStatus.OutputRejected);}
  return result;
 }
 public async Task<IReadOnlyList<string>> TranslateManyAsync(IReadOnlyList<string> texts,CancellationToken token=default){
  var results=await inner.TranslateManyAsync(texts,token).ConfigureAwait(false);if(results.Count!=texts.Count)throw new TranslatorException(TranslatorStatus.OutputRejected);
  return texts.Select((source,i)=>{if(StyledAreaText.IsStyled(source)){var value=Styled(source,results[i]);if(validateArabic&&!ArabicOutputQuality.Accepts(source,value)){NoteRejected(source,value);return "";}return value;}var original=DialogueProfile.Arabic(source,results[i],game);var result=CommunityCorrections.Improve(game,source,original);if(validateArabic&&ArabicRegister.NeedsRephrase(source,result)&&!ArabicRegister.NeedsRephrase(source,original))result=original;if(validateArabic)result=ArabicRepetition.Normalize(source,ArabicRegister.Normalize(ArabicGameNames.Localize(source,result)));if(validateArabic&&!ArabicOutputQuality.Accepts(source,result)){NoteRejected(source,result);return "";}return result;}).ToArray();
 }
 public bool SupportsStyledAreas=>inner.SupportsStyledAreas;
 public int PreferredBatchSize=>inner.PreferredBatchSize;
 public bool BatchesTransport=>inner.BatchesTransport;
 public void PrepareQueued(string text,CancellationToken token=default)=>inner.PrepareQueued(joinLines?ArabicOutputQuality.DialogueInput(text):text,token);
 public bool Prefetches=>inner.Prefetches;
 public void Prefetch(string text)=>inner.Prefetch(text);
 public IReadOnlyList<GameTranslator.Core.Dubbing.SpokenLine> SpokenLines(string text)=>inner.SpokenLines(text);
}
