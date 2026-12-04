// SPDX-License-Identifier: AGPL-3.0-only
using System.Xml;using System.Xml.Linq;using System.Text;
namespace GameTranslator.Core;
public sealed record StyledRun(string Text,bool Bold=false,TextBox? SourceIcon=null);
/// <summary>Restricted internal XML for spatial emphasis. Never interpreted as executable HTML.</summary>
public static class StyledAreaText
{
 public static bool IsStyled(string text)=>text.Trim().StartsWith("<ag>",StringComparison.Ordinal)&&text.Trim().EndsWith("</ag>",StringComparison.Ordinal);
 private static XElement Parse(string text){if(text.Length>16000)throw new FormatException();using var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null});var root=XElement.Load(reader);if(root.Name!="ag"||root.DescendantsAndSelf().Any(e=>e.Name!="ag"&&e.Name!="b"&&e.Name!="i")||root.DescendantsAndSelf().Count()>512||root.DescendantsAndSelf().Any(e=>e.Attributes().Any(a=>e.Name!="i"||a.Name!="n")))throw new FormatException();return root;}
 public static string Encode(IEnumerable<StyledRun> runs){var root=new XElement("ag");int icon=0;foreach(var run in runs){if(run.SourceIcon is not null)root.Add(new XElement("i",new XAttribute("n",icon++)));else if(run.Bold)root.Add(new XElement("b",run.Text));else root.Add(new XText(run.Text));}return root.ToString(SaveOptions.DisableFormatting);}
 public static IReadOnlyList<StyledRun> Decode(string text,IReadOnlyList<StyledRun>? source=null){var output=new List<StyledRun>();var icons=source?.Where(r=>r.SourceIcon is not null).ToArray()??[];var used=new HashSet<int>();void Walk(XNode node,bool bold){if(node is XText t)output.Add(new(t.Value,bold));else if(node is XElement e){if(e.Name=="i"){if(!int.TryParse(e.Attribute("n")?.Value,out var n)||n<0||source is not null&&(n>=icons.Length||!used.Add(n)))throw new FormatException();output.Add(new("",bold,source is null?new(0,0,1,1):icons[n].SourceIcon));}else foreach(var child in e.Nodes())Walk(child,bold||e.Name=="b");}}foreach(var node in Parse(text).Nodes())Walk(node,false);if(source is not null&&used.Count!=icons.Length)throw new FormatException();return output;}
 public static string Plain(string text){if(!IsStyled(text))return text;try{return string.Concat(Decode(text).Select(r=>r.Text));}catch{return text;}}
 // A missing OCR/provider icon must not invalidate an otherwise valid Arabic sentence.
 // The pixels stay grounded in the source; no guessed Unicode icon is introduced.
 public static string RestoreSourceIcons(string source,string translated){
  if(!IsStyled(source)||!IsStyled(translated))return translated;
  try{var required=Decode(source);try{Decode(translated,required);return translated;}catch(FormatException){}
   var actual=Decode(translated);if(!ArabicOutputQuality.Accepts(Plain(source),Plain(translated)))return translated;
   return Encode(actual.Where(r=>r.SourceIcon is null).Concat(required.Where(r=>r.SourceIcon is not null)));
  }catch(Exception error)when(error is FormatException or XmlException){return translated;}
 }
 public static string MapText(string text,Func<string,string> map){var root=Parse(text);foreach(var t in root.DescendantNodes().OfType<XText>().ToArray())t.Value=map(t.Value);return root.ToString(SaveOptions.DisableFormatting);}
 public static bool Accepts(string source,string translated){try{if(!IsStyled(translated))return false;var s=Decode(source);Decode(translated,s);return ArabicOutputQuality.Accepts(Plain(source),Plain(translated));}catch{return false;}}
}
