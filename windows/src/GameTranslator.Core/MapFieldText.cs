// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;
public static class MapFieldText
{
 public static readonly IReadOnlyDictionary<string,string> Labels=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){["GOAL"]="الهدف",["FEATURES"]="المزايا",["SECURITY"]="الحراسة",["TAKE VALUE"]="قيمة الغنيمة",["KEY VALUABLES"]="المقتنيات الثمينة",["CASH DRAWER"]="صندوق النقود",["VAULT"]="الخزنة",["SELL VALUE"]="قيمة البيع",["REGISTRATION FEE"]="رسوم التسجيل",["PARKING SPOTS"]="مواقف المركبات",["STYLE"]="الطراز"};
 public static bool NumericToken(string text)=>Regex.IsMatch(text.Trim(),@"^(?=[\s\S]*[0-9?])[0-9$£€¥%,./\s?+–—−\-]+(?:\s*[bB¢₿฿])?$");
 public static bool Value(string text)=>NumericToken(text)&&(!text.Contains('/')||text.Split('/').All(p=>p.Any(char.IsDigit)||p.Contains('?')));
 public static string RepairValue(string text){var repaired=text.Replace('O','0').Replace('o','0').Replace('I','1').Replace('l','1');return (text.Any(char.IsDigit)||text.Contains('$'))&&NumericToken(repaired)?repaired:text;}
 public static string Role(string text)=>Labels.ContainsKey(text.Trim())?"field-label":NumericToken(text)||Regex.IsMatch(text.Trim(),@"^(HIGH|MEDIUM|LOW|FORMAL|CASUAL|SPORTS|SPORT|LUXURY)$",RegexOptions.IgnoreCase)?"field-value":"";
 public static string? Ready(string source){var plain=StyledAreaText.Plain(source).Trim();if(NumericToken(plain))plain=Regex.Replace(plain,@"\s*[bB¢₿฿]$","");var value=Labels.GetValueOrDefault(plain);value??=plain.ToUpperInvariant() switch{"HIGH"=>"مرتفعة","MEDIUM"=>"متوسطة","LOW"=>"منخفضة","FORMAL"=>"رسمي","CASUAL"=>"غير رسمي","SPORT" or "SPORTS"=>"رياضي","LUXURY"=>"فاخر",_=>NumericToken(plain)?plain:null};if(value is not null&&NumericToken(plain)&&plain.Any(char.IsDigit))value="\u2066"+value+"\u2069";return value is null?null:StyledAreaText.IsStyled(source)?StyledAreaText.Encode(new[]{new StyledRun(value,Labels.ContainsKey(plain))}.Concat(StyledAreaText.Decode(source).Where(r=>r.SourceIcon is not null))):value;}
 public static Reading Split(Reading reading){var rows=reading.Lines.SelectMany(line=>{
  var key=Labels.Keys.OrderByDescending(k=>k.Length).FirstOrDefault(k=>line.Text.StartsWith(k+" ",StringComparison.OrdinalIgnoreCase));if(key is null||line.Box is not {} box)return new[]{line};var tail=line.Text[(key.Length+1)..].Trim();if(Role(tail)!="field-value"&&!NumericToken(tail))return new[]{line};int count=key.Split(' ').Length;var words=line.Words??[];var first=words.Take(count).ToArray();var last=words.Skip(count).ToArray();TextBox Bounds(TextWord[] w,TextBox fallback)=>w.Length>0?w.Select(x=>x.Box).Aggregate((a,b)=>a.Union(b)):fallback;
  return new[]{line with{Text=key,Box=Bounds(first,box with{Right=(box.Left+box.Right)/2}),Words=first},line with{Text=tail,Box=Bounds(last,box with{Left=(box.Left+box.Right)/2}),Words=last}};
 }).ToList();
 foreach(var label in rows.Where(l=>l.Text.Trim().Equals("GOAL",StringComparison.OrdinalIgnoreCase)&&l.Box is not null).ToArray()){var b=label.Box!.Value;var pieces=rows.Where(l=>l!=label&&l.Box is {} v&&NumericToken(l.Text)&&v.Left>b.Right-.02&&Math.Abs((v.Top+v.Bottom-b.Top-b.Bottom)/2)<Math.Max(v.Bottom-v.Top,b.Bottom-b.Top)*.9).OrderBy(l=>l.Box!.Value.Left).ToArray();if(pieces.Length<2)continue;string text=string.Join(" ",pieces.Select(l=>l.Text.Trim()));if(!Value(text))continue;var combined=pieces[0] with{Text=text,Box=pieces.Select(l=>l.Box!.Value).Aggregate((a,b)=>a.Union(b)),Words=pieces.SelectMany(l=>l.Words??[]).ToArray()};rows.RemoveAll(l=>pieces.Contains(l));rows.Add(combined);}
 return new(rows.OrderBy(l=>l.Box?.Top??0).ThenBy(l=>l.Box?.Left??0));
 }
}
