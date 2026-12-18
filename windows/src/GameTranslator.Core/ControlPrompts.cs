// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;
/// <summary>Translate only recognized instructions. Never turn a timer, HUD number or scene text into a prompt.</summary>
public static class ControlPrompts
{
 private static readonly IReadOnlyDictionary<string,string> Labels=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){["SCROLL"]="تمرير",["REMOVE DESTINATION"]="إزالة الوجهة",["INVITE LUCIA"]="دعوة لوسيا",["PHOTO STUDIO"]="استوديو التصوير",["SEND"]="إرسال",["OPEN BUCKME"]="فتح باك مي",["CANCEL"]="إلغاء",["CONFIRM"]="تأكيد",["ROTATE"]="تدوير",["NEXT"]="التالي",["PREVIOUS"]="السابق",["RECENTER"]="إعادة التوسيط",["2D VIEW"]="عرض ثنائي الأبعاد",["3D VIEW"]="عرض ثلاثي الأبعاد",["ADD MARKER"]="إضافة علامة",["REMOVE MARKER"]="إزالة العلامة",["SET DESTINATION"]="تعيين الوجهة",["CLOSE MENU"]="إغلاق القائمة",["PUSH/PULL"]="دفع / سحب",["BEND"]="ثني",["RESET"]="إعادة الضبط",["EXIT"]="خروج",["BACK"]="رجوع",["SELECT"]="اختيار",["ZOOM"]="تكبير / تصغير",
  ["INTERACT"]="تفاعل",["PICK UP"]="التقاط",["JUMP"]="قفز",["RELOAD"]="إعادة التلقيم",
  ["SPRINT"]="ركض سريع",["AIM"]="تصويب",["FIRE"]="إطلاق النار",["CROUCH"]="انحناء",
  ["NEXT TAB"]="التبويب التالي",["PREVIOUS TAB"]="التبويب السابق",
  ["CHANGE CAMERA"]="تغيير الكاميرا",["CHANGE VIEW"]="تغيير العرض",["PHOTO MODE"]="وضع التصوير"};
 private static string Clean(string text)=>Regex.Replace(text.Trim(),@"\s+"," ").Replace("ADDMARKER","ADD MARKER",StringComparison.OrdinalIgnoreCase).Replace("CLOSEMENU","CLOSE MENU",StringComparison.OrdinalIgnoreCase).Replace("SETDESTINATION","SET DESTINATION",StringComparison.OrdinalIgnoreCase).Replace("PUSH / PULL","PUSH/PULL",StringComparison.OrdinalIgnoreCase).Replace("2DVIEW","2D VIEW",StringComparison.OrdinalIgnoreCase).Replace("3DVIEW","3D VIEW",StringComparison.OrdinalIgnoreCase);
 private static bool Button(string text)=>Regex.IsMatch(text,@"^[()\[\] ]*[\p{L}©®○◯△□✕×][()\[\] ]*$")||Regex.IsMatch(text,@"^[()\[\] ]*(?:A|B|X|Y|O|L|R|LS|RS|L1|L2|L3|R1|R2|R3|LT|RT|LB|RB|○|◯|△|□|✕|×|ⓐ|ⓑ|ⓧ|ⓨ|®|Ⓡ|Ⓛ)[()\[\] ]*$",RegexOptions.IgnoreCase);
 private static (string Label,string Button,bool Prefix)? Parse(string text){var value=Clean(text);foreach(var label in Labels.Keys.OrderByDescending(k=>k.Length)){if(value.Equals(label,StringComparison.OrdinalIgnoreCase))return(label,"",false);if(value.StartsWith(label+" ",StringComparison.OrdinalIgnoreCase)&&Button(value[(label.Length+1)..]))return(label,value[(label.Length+1)..],false);if(value.EndsWith(" "+label,StringComparison.OrdinalIgnoreCase)&&Button(value[..^(label.Length+1)]))return(label,value[..^(label.Length+1)],true);}return null;}
 public static string? Ready(string text)=>Parse(text) is {} p?Labels[p.Label]:null;
 public static Reading Select(Reading reading)=>new(reading.Lines.SelectMany<TextLine,TextLine>(line=>{
  if(Ready(line.Text) is not null)return new[]{line};
  var matches=Regex.Matches(Clean(line.Text),@"(?<![A-Za-z])(?:"+string.Join("|",Labels.Keys.OrderByDescending(k=>k.Length).Select(Regex.Escape))+@")(?![A-Za-z])",RegexOptions.IgnoreCase);
  if(matches.Count<2)return Array.Empty<TextLine>();
  var result=new List<TextLine>();string joined=line.Words is {Count:>0}?string.Join(" ",line.Words.Select(w=>w.Text)):Clean(line.Text);
  var starts=Regex.Matches(joined,@"(?<![A-Za-z])(?:"+string.Join("|",Labels.Keys.OrderByDescending(k=>k.Length).Select(Regex.Escape))+@")(?![A-Za-z])",RegexOptions.IgnoreCase);
  for(int i=0;i<starts.Count;i++){int start=starts[i].Index,end=i+1<starts.Count?starts[i+1].Index:joined.Length;string text=joined[start..end].Trim();if(Ready(text) is null)continue;var selected=new List<TextWord>();int at=0;foreach(var word in line.Words??[]){if(at>=start&&at<end)selected.Add(word);at+=word.Text.Length+1;}var box=selected.Count>0?selected.Select(w=>w.Box).Aggregate((a,b)=>a.Union(b)):line.Box;result.Add(line with{Text=text,Box=box,Words=selected});}return result;
 }));
 private static readonly Regex ExplicitButton=new(
  @"^(?:[\[(](?:[ABXY]|L[123BTS]|R[123BTS])[\])]|L[123BTS]|R[123BTS]|[○◯△□✕×ⒶⒷⓍⓎⓐⓑⓧⓨⓇⓁ])$",
  RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

 internal static Reading SpatialLabels(Reading reading,int width,int height)
 {
  var labels=new List<TextLine>();
  foreach(var row in reading.Lines)
  {
   var words=row.Words;
   if(words is not {Count:>1}||Parse(row.Text) is not null||ButtonPrompts.IsPrompt(row.Text)||
       CorroboratedXbox(words[0],words.Skip(1),row,true)||CorroboratedXbox(words[^1],words.Take(words.Count-1),row,false)){Add(row);continue;}
   int start=0;
   double lineHeight=(row.LineHeight??(row.Box is {} b?b.Bottom-b.Top:.035))*height;
   for(int i=1;i<=words.Count;i++)
   {
    if(i<words.Count&&(words[i].Box.Left-words[i-1].Box.Right)*width<lineHeight*1.35)continue;
    var group=words.Skip(start).Take(i-start).ToArray();
    Add(row with{Text=string.Join(" ",group.Select(w=>w.Text)),Box=group.Select(w=>w.Box).Aggregate((a,b)=>a.Union(b)),Words=group});
    start=i;
   }
  }
  return new(labels);

  bool CorroboratedXbox(TextWord glyph,IEnumerable<TextWord> labelWords,TextLine row,bool prefix)
  {
   if(width<=0||height<=0||glyph.Text is not ("A" or "B" or "X" or "Y")||row.Box is not {} b)return false;
   var words=labelWords.ToArray();
   string body=string.Join(' ',words.Select(w=>w.Text));
   if(words.Length is <1 or >5||body.Length>45||body.Count(char.IsLetter)<3||
       body.IndexOfAny(['.','!',':','?',';'])>=0||!char.IsUpper(body[0])||PhoneReadingEvidence.IsDialogue(body))return false;
   double rowHeight=Math.Max(.015,row.LineHeight??b.Bottom-b.Top);
   double glyphX=(glyph.Box.Left+glyph.Box.Right)/2;
   return reading.Lines.Any(peer=>{
    var known=Parse(peer.Text);
    if(known is not {} parsed||parsed.Button.Length==0||parsed.Prefix!=prefix||
       peer.Box is not {} pb||peer.Words is not {Count:>1} cw)return false;
    var pg=prefix?cw[0]:cw[^1];
    if(pg.Text.Trim('(',')','[',']') is not ("A" or "B" or "X" or "Y")&&!ExplicitButton.IsMatch(pg.Text))return false;
    double dy=Math.Abs((pb.Top+pb.Bottom-b.Top-b.Bottom)/2);
    return dy>=rowHeight*.65&&dy<=Math.Min(.27,rowHeight*5)&&
        Math.Abs((pg.Box.Left+pg.Box.Right)/2-glyphX)<=Math.Max(.021,.90*rowHeight*height/width);
   });
  }

  void Add(TextLine line)
  {
   var pieces=Select(new Reading([line])).Lines;
   foreach(var piece in pieces.Count>0?pieces:new[]{line})
   {
    if(piece.Box is null)continue;
    var words=piece.Words;
    var parsed=Parse(piece.Text);
    if(parsed is {Button:""}){labels.Add(piece with{Text=parsed.Value.Label});continue;}
    if(words is not {Count:>1})
    {
     if(parsed is { } known&&piece.Box is { } b)
     {
      double glyphWidth=Math.Min((b.Right-b.Left)*.35,(piece.LineHeight??b.Bottom-b.Top)*height/width*1.25);
      var textBox=known.Prefix?b with{Left=b.Left+glyphWidth}:b with{Right=b.Right-glyphWidth};
      labels.Add(piece with{Text=known.Label,Box=textBox});
     }
     continue;
    }
    bool prompt=ButtonPrompts.IsPrompt(piece.Text);
    bool inferredPrefix=CorroboratedXbox(words[0],words.Skip(1),piece,true);
    bool inferredSuffix=CorroboratedXbox(words[^1],words.Take(words.Count-1),piece,false);
    bool prefix=parsed?.Prefix??(inferredPrefix||ExplicitButton.IsMatch(words[0].Text)||
        prompt&&(words[0].Text is "X" or "O" or "OPTIONS" or "TOUCHPAD"));
    var glyph=prefix?words[0]:words[^1];
    TextWord[] body;
    if(parsed is not null)
     body=(prefix?words.Skip(1):words.Take(words.Count-1)).ToArray();
    else if(prompt&&words.Count>=4&&words[2].Text.Equals("to",StringComparison.OrdinalIgnoreCase))
     body=words.Skip(3).ToArray();
    else
    {
     if(!ExplicitButton.IsMatch(glyph.Text)&&!(prefix&&prompt)&&!(prefix?inferredPrefix:inferredSuffix))continue;
     static bool GlyphPart(TextWord word)=>ExplicitButton.IsMatch(word.Text)||word.Text is "+" or "/" or "OPTIONS" or "TOUCHPAD";
     body=(prefix?words.Skip(1).SkipWhile(GlyphPart):words.Take(words.Count-1).Reverse().SkipWhile(GlyphPart).Reverse()).ToArray();
    }
    var label=Clean(string.Join(" ",body.Select(w=>w.Text)));
    if(label.Length>58||label.Count(char.IsLetter)<2||body.Length>7||PhoneReadingEvidence.IsDialogue(label))continue;
    labels.Add(piece with{Text=parsed?.Label??label,Words=body,Box=body.Select(w=>w.Box).Aggregate((a,b)=>a.Union(b))});
   }
  }
 }
 public static string Display(string source,string translated,bool image){if(translated.Length==0||image||Parse(source) is not {} p||p.Button.Length==0)return translated;string b=p.Button.Trim('(',')','[',']',' ');b=b.ToUpperInvariant() switch{"A"=>"Ⓐ","B"=>"Ⓑ","X"=>"Ⓧ","Y"=>"Ⓨ","O"=>"○",_=>b};return translated+" \u2066"+b+"\u2069";}
 public static PanelLayout Build(Frame frame,Reading reading){var cells=new List<PanelCell>();var symbols=Frame.Blank(frame.Width,frame.Height);bool hasSymbols=false;foreach(var line in Select(reading).Lines.Where(l=>l.Box is not null).Take(20)){
  var parsed=Parse(line.Text)!.Value;var box=line.Box!.Value;var words=line.Words??[];bool copied=false;
  if(parsed.Button.Length>0&&words.Count>1){int labelWords=parsed.Label.Split(' ').Length;for(int n=1;n<words.Count;n++){var label=parsed.Prefix?words.Skip(words.Count-n):words.Take(n);if(Clean(string.Join(" ",label.Select(w=>w.Text))).Equals(parsed.Label,StringComparison.OrdinalIgnoreCase)){labelWords=n;break;}}var glyph=parsed.Prefix?words.Take(Math.Max(1,words.Count-labelWords)).ToArray():words.Skip(labelWords).ToArray();var text=parsed.Prefix?words.Skip(glyph.Length).ToArray():words.Take(labelWords).ToArray();if(glyph.Length>0&&text.Length>0){var icon=glyph.Select(w=>w.Box).Aggregate((a,b)=>a.Union(b));double pad=(line.LineHeight??box.Bottom-box.Top)*.18;int l=Math.Max(0,(int)((icon.Left-pad)*frame.Width)),r=Math.Min(frame.Width,(int)Math.Ceiling((icon.Right+pad)*frame.Width)),t=Math.Max(0,(int)((icon.Top-pad)*frame.Height)),b=Math.Min(frame.Height,(int)Math.Ceiling((icon.Bottom+pad)*frame.Height));for(int y=t;y<b;y++)for(int x=l;x<r;x++){int n=y*frame.Stride+x*4;int destination=y*symbols.Stride+x*4;Array.Copy(frame.Pixels,n,symbols.Pixels,destination,4);symbols.Pixels[destination+3]=255;}box=text.Select(w=>w.Box).Aggregate((a,b)=>a.Union(b));copied=hasSymbols=true;}}
  if(!copied){double h=(line.LineHeight??box.Bottom-box.Top)*frame.Height;int x0=Math.Clamp((int)(box.Right*frame.Width+h*.15),0,frame.Width),x1=Math.Min(frame.Width,(int)(box.Right*frame.Width+h*4)),y0=Math.Max(0,(int)(box.Top*frame.Height-h*.3)),y1=Math.Min(frame.Height,(int)(box.Bottom*frame.Height+h*.3));int l=x1,r=-1,t=y1,b=-1,count=0;var bg=SpatialText.Sample(frame,box);for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++){int n=y*frame.Stride+x*4;if(Math.Min(frame.Pixels[n],Math.Min(frame.Pixels[n+1],frame.Pixels[n+2]))>180&&Math.Max(Math.Abs(frame.Pixels[n]-bg[2]),Math.Max(Math.Abs(frame.Pixels[n+1]-bg[1]),Math.Abs(frame.Pixels[n+2]-bg[0])))>50){l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);count++;}}if(count>=8&&r-l>=h*.3&&r-l<=h*2.2&&b-t<=h*2.2){for(int y=Math.Max(0,t-2);y<Math.Min(frame.Height,b+3);y++)for(int x=Math.Max(0,l-2);x<Math.Min(frame.Width,r+3);x++){int src=y*frame.Stride+x*4,dst=y*symbols.Stride+x*4;Array.Copy(frame.Pixels,src,symbols.Pixels,dst,4);symbols.Pixels[dst+3]=255;}copied=hasSymbols=true;}}
  cells.Add(new(line.Text,"",box,"#161C28","#FFFFFF",line.LineHeight??box.Bottom-box.Top,Heading:true,Role:copied?"control-image":"control-glyph"));
 }
 var laidOut=cells.Select(cell=>{var peers=cells.Where(c=>Math.Abs(c.Box.Right-cell.Box.Right)<.12&&Parse(c.Source)?.Prefix!=true).ToArray();double left=Parse(cell.Source)?.Prefix==true||peers.Length==0?cell.Box.Left:peers.Min(c=>c.Box.Left);var next=cells.Where(c=>c.Box.Top>cell.Box.Top+cell.LineHeight*.5).Select(c=>c.Box.Top).DefaultIfEmpty(Math.Min(1,cell.Box.Top+Math.Max(cell.LineHeight*2.2,.08))).Min();return cell with{Box=cell.Box with{Left=left,Bottom=Math.Max(cell.Box.Bottom,Math.Min(1,next-.008))}};}).ToArray();
 return new(frame.Width,frame.Height,"controls",hasSymbols?SpatialText.Png(symbols,true,1920,1920):null,laidOut);}
}
