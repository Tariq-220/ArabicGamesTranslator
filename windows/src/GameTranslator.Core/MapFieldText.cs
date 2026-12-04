// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;
public static class MapFieldText
{
 public static readonly IReadOnlyDictionary<string,string> Labels=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){["GOAL"]="الهدف",["FEATURES"]="المزايا",["SECURITY"]="الحراسة",["TAKE VALUE"]="قيمة الغنيمة",["KEY VALUABLES"]="المقتنيات الثمينة",["CASH DRAWER"]="صندوق النقود",["VAULT"]="الخزنة",["SELL VALUE"]="قيمة البيع",["REGISTRATION FEE"]="رسوم التسجيل",["PARKING SPOTS"]="مواقف المركبات",["STYLE"]="الطراز"};
 public static bool Value(string text)=>Regex.IsMatch(text.Trim(),@"^(?=[\s\S]*[0-9?])[0-9$£€¥%,./\s?+–—−\-]+(?:\s*[bB¢₿฿])?$");
 public static string Role(string text)=>Labels.ContainsKey(text.Trim())?"field-label":Value(text)||Regex.IsMatch(text.Trim(),@"^(HIGH|MEDIUM|LOW)$",RegexOptions.IgnoreCase)?"field-value":"";
 public static string? Ready(string source){var plain=StyledAreaText.Plain(source).Trim();if(Value(plain))plain=Regex.Replace(plain,@"\s*[bB¢₿฿]$","");var value=Labels.GetValueOrDefault(plain);value??=plain.ToUpperInvariant() switch{"HIGH"=>"مرتفعة","MEDIUM"=>"متوسطة","LOW"=>"منخفضة",_=>Value(plain)?plain:null};if(value is not null&&Value(plain)&&plain.Any(char.IsDigit))value="\u2066"+value+"\u2069";return value is null?null:StyledAreaText.IsStyled(source)?StyledAreaText.Encode(new[]{new StyledRun(value,Labels.ContainsKey(plain))}.Concat(StyledAreaText.Decode(source).Where(r=>r.SourceIcon is not null))):value;}
 public static Reading Split(Reading reading)=>new(reading.Lines.SelectMany(line=>{
  var key=Labels.Keys.OrderByDescending(k=>k.Length).FirstOrDefault(k=>line.Text.StartsWith(k+" ",StringComparison.OrdinalIgnoreCase));if(key is null||line.Box is not {} box)return new[]{line};var tail=line.Text[(key.Length+1)..].Trim();if(Role(tail)!="field-value")return new[]{line};int count=key.Split(' ').Length;var words=line.Words??[];var first=words.Take(count).ToArray();var last=words.Skip(count).ToArray();TextBox Bounds(TextWord[] w,TextBox fallback)=>w.Length>0?w.Select(x=>x.Box).Aggregate((a,b)=>a.Union(b)):fallback;
  return new[]{line with{Text=key,Box=Bounds(first,box with{Right=(box.Left+box.Right)/2}),Words=first},line with{Text=tail,Box=Bounds(last,box with{Left=(box.Left+box.Right)/2}),Words=last}};
 }));
}
