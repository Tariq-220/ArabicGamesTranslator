// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;
/// <summary>Keep source card geometry, measured emphasis and icons; send no images to the translator.</summary>
public static class SourceCardLayout
{
 private static bool KnownMissionHeading(string source)=>source.Trim().ToUpperInvariant() is
     "TAKE OUT KITTY LITTER" or "ROCKRIDGE LAB" or "SABER SHIPPING FACILITY" or "MEET WITH ABE" or
     "RANDY'S WISH LIST" or "DUNK'S ROBBERY TIPS" or "STEAL VEHICLES FOR MOSES" or "SPEAK TO YASMANI FOR WORK";
 internal static bool MapHeading(string text)=>KnownMissionHeading(text)||
     text.Any(char.IsLetter)&&text.Where(char.IsLetter).All(char.IsUpper);
 internal static bool VerifiedNamedHeading(string text)=>KnownMissionHeading(text);
 static bool Colorful(Frame f,TextBox b){int count=0;for(int y=Math.Max(0,(int)(b.Top*f.Height));y<Math.Min(f.Height,b.Bottom*f.Height);y+=2)for(int x=Math.Max(0,(int)(b.Left*f.Width));x<Math.Min(f.Width,b.Right*f.Width);x+=2){int i=y*f.Stride+x*4,r=f.Pixels[i+2],g=f.Pixels[i+1],blue=f.Pixels[i];if(Math.Max(r,Math.Max(g,blue))-Math.Min(r,Math.Min(g,blue))>65)count++;}return count>=3;}
 static bool DarkSurround(Frame frame,TextBox box){int dark=0,total=0;double dx=2d/frame.Width,dy=2d/frame.Height;foreach(var t in new[]{.1,.3,.5,.7,.9})foreach(var (x,y) in new[]{(box.Left+(box.Right-box.Left)*t,box.Top-dy),(box.Left+(box.Right-box.Left)*t,box.Bottom+dy),(box.Left-dx,box.Top+(box.Bottom-box.Top)*t),(box.Right+dx,box.Top+(box.Bottom-box.Top)*t)}){int i=Math.Clamp((int)(y*frame.Height),0,frame.Height-1)*frame.Stride+Math.Clamp((int)(x*frame.Width),0,frame.Width-1)*4;total++;if(Math.Max(frame.Pixels[i],Math.Max(frame.Pixels[i+1],frame.Pixels[i+2]))<125)dark++;}return dark>=total*.65;}
 static bool Symbol(Frame f,TextWord w)=>w.Text is "$" or "&"||w.Text.Length<=2&&(w.Box.Right-w.Box.Left)*f.Width<=(w.Box.Bottom-w.Box.Top)*f.Height*2.2&&Colorful(f,w.Box)&&DarkSurround(f,w.Box);
 static readonly byte[] MapBackground=[22,28,40];
 static double Stroke(Frame f,TextWord word){var bg=SpatialText.Sample(f,word.Box);var runs=new List<int>();int h=Math.Max(1,(int)((word.Box.Bottom-word.Box.Top)*f.Height));for(int y=Math.Max(0,(int)(word.Box.Top*f.Height));y<Math.Min(f.Height,word.Box.Bottom*f.Height);y++){int n=0;for(int x=Math.Max(0,(int)(word.Box.Left*f.Width));x<Math.Min(f.Width,word.Box.Right*f.Width);x++){int i=y*f.Stride+x*4;if(Math.Max(Math.Abs(f.Pixels[i+2]-bg[0]),Math.Max(Math.Abs(f.Pixels[i+1]-bg[1]),Math.Abs(f.Pixels[i]-bg[2])))>65)n++;else if(n>0){if(n<h*.4)runs.Add(n);n=0;}}if(n>0&&n<h*.4)runs.Add(n);}return runs.Count<3?0:runs.Order().ElementAt(runs.Count/3)/(double)h;}
 // Colored pictograms may have no OCR word at all. Keep only compact components
 // next to a measured text row, excluding the recognized letters themselves.
 static IReadOnlyList<TextBox> Icons(Frame frame,Reading reading)
 {
  var mask=new bool[frame.Width*frame.Height];var excluded=new bool[mask.Length];var rows=reading.Lines.Where(l=>l.Box is not null).ToArray();
  foreach(var word in rows.SelectMany(l=>l.Words??[]))for(int y=Math.Max(0,(int)(word.Box.Top*frame.Height)-1);y<Math.Min(frame.Height,word.Box.Bottom*frame.Height+1);y++)for(int x=Math.Max(0,(int)(word.Box.Left*frame.Width)-1);x<Math.Min(frame.Width,word.Box.Right*frame.Width+1);x++)excluded[y*frame.Width+x]=true;
  foreach(var row in rows){var b=row.Box!.Value;double h=(row.LineHeight??b.Bottom-b.Top)*frame.Height;bool title=MapHeading(row.Text);double pad=title?.9:.35;int top=Math.Max(0,(int)(b.Top*frame.Height-h*pad)),bottom=Math.Min(frame.Height,(int)(b.Bottom*frame.Height+h*pad));
   for(int y=top;y<bottom;y++)for(int x=Math.Max(0,(int)(b.Left*frame.Width-h*(title?3.2:2.2)));x<Math.Min(frame.Width,b.Right*frame.Width+h*2.2);x++){
    if(excluded[y*frame.Width+x])continue;
    int n=y*frame.Stride+x*4;int r=frame.Pixels[n+2],g=frame.Pixels[n+1],blue=frame.Pixels[n];if(Math.Max(r,Math.Max(g,blue))-Math.Min(r,Math.Min(g,blue))>70&&Math.Max(r,Math.Max(g,blue))>125)mask[y*frame.Width+x]=true;
   }
  }
  var icons=new List<TextBox>();for(int start=0;start<mask.Length&&icons.Count<12;start++){if(!mask[start])continue;var pending=new Stack<int>();pending.Push(start);mask[start]=false;int l=frame.Width,t=frame.Height,r=0,b=0,count=0;while(pending.TryPop(out var at)){int x=at%frame.Width,y=at/frame.Width;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);count++;void Add(int n){if(mask[n]){mask[n]=false;pending.Push(n);}}if(x>0)Add(at-1);if(x+1<frame.Width)Add(at+1);if(y>0)Add(at-frame.Width);if(y+1<frame.Height)Add(at+frame.Width);}
   double h=rows.Select(row=>(row.LineHeight??row.Box!.Value.Bottom-row.Box.Value.Top)*frame.Height).DefaultIfEmpty(20).Average();if(count>=6&&r-l>=3&&b-t>=3&&r-l<=h*2.2&&b-t<=h*2.2&&DarkSurround(frame,new(l/(double)frame.Width,t/(double)frame.Height,(r+1d)/frame.Width,(b+1d)/frame.Height)))icons.Add(new(Math.Max(0,l-1)/(double)frame.Width,Math.Max(0,t-1)/(double)frame.Height,Math.Min(frame.Width,r+2)/(double)frame.Width,Math.Min(frame.Height,b+2)/(double)frame.Height));
  }return icons;
 }
 static IEnumerable<TextBox> UnreadFieldSymbols(Frame frame,TextLine[] rows,IReadOnlyList<TextBox> known){
  foreach(var label in rows.Where(l=>l.Box is not null&&(l.Text.Trim().Equals("KEY VALUABLES",StringComparison.OrdinalIgnoreCase)||l.Text.Trim().Equals("FEATURES",StringComparison.OrdinalIgnoreCase)))){
   var b=label.Box!.Value;double h=b.Bottom-b.Top,cy=(b.Top+b.Bottom)/2;
   if(rows.Any(l=>l!=label&&l.Box is {} v&&MapFieldText.Role(l.Text)=="field-value"&&Math.Abs((v.Top+v.Bottom)/2-cy)<h*.8)||known.Any(v=>v.Left>.5&&Math.Abs((v.Top+v.Bottom)/2-cy)<h))continue;
   int left=frame.Width,right=-1,top=frame.Height,bottom=-1,n=0;for(int y=Math.Max(0,(int)((b.Top-h*.4)*frame.Height));y<Math.Min(frame.Height,(b.Bottom+h*.4)*frame.Height);y++)for(int x=frame.Width/2;x<frame.Width*.99;x++){int at=y*frame.Stride+x*4;if(Math.Min(frame.Pixels[at],Math.Min(frame.Pixels[at+1],frame.Pixels[at+2]))>180){left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);n++;}}
   if(n<6||right-left>h*frame.Height*5||bottom-top>h*frame.Height*2)continue;var icon=new TextBox(Math.Max(0,left-1)/(double)frame.Width,Math.Max(0,top-1)/(double)frame.Height,Math.Min(frame.Width,right+2)/(double)frame.Width,Math.Min(frame.Height,bottom+2)/(double)frame.Height);if(DarkSurround(frame,icon))yield return icon;
  }
 }
 static bool KnownMissionIcon(TextWord word,TextLine line,Reading reading)=>ControlPrompts.Ready(line.Text) is not null&&(word==line.Words?.FirstOrDefault()||word==line.Words?.LastOrDefault())&&Regex.IsMatch(word.Text,@"^[ABXYLR○◯△□✕×]$",RegexOptions.IgnoreCase)||word==line.Words?.FirstOrDefault()&&Regex.IsMatch(string.Join(" ",(line.Words??[]).Select(w=>w.Text)),@"^[JL]\s+(?:Jason|Lucia) only$",RegexOptions.IgnoreCase)||word.Text=="J"&&word==line.Words?.LastOrDefault()&&Regex.IsMatch(reading.Text,@"\btracked vehicles\s*&\s*J\s*$",RegexOptions.IgnoreCase)||word.Text=="n"&&word==line.Words?.FirstOrDefault()&&Regex.IsMatch(line.Text,@"^n MEET DRE'QU[ÅA]N$",RegexOptions.IgnoreCase);
 // Use measured text boxes, leaving the game's icons and numeric values visible.
 internal static PanelLayout BuildMapOverlay(Frame frame,Reading reading,double? fontPixels)
 {
  var rows=reading.Lines.Where(l=>l.Box is not null).OrderBy(l=>l.Box!.Value.Top).ToArray();
  var blocks=new List<List<TextLine>>();
  bool IsProse(TextLine line)=>MapFieldText.Role(line.Text).Length==0&&line.Text.Any(char.IsLower)&&
      !MapHeading(line.Text);
  foreach(var row in rows.Where(l=>!MapFieldText.NumericToken(l.Text)).Take(32))
  {
   var box=row.Box!.Value;
   if(box.Right<=box.Left||box.Bottom<=box.Top)continue;
   var prior=blocks.LastOrDefault();
   var last=prior?.Last();
   var h=row.LineHeight??box.Bottom-box.Top;
   if(last?.Box is {} above&&IsProse(last)&&IsProse(row)&&!Regex.IsMatch(last.Text,@"[.!?]$")&&
      box.Top>=above.Bottom-h*.10&&box.Top-above.Bottom<h*.95&&Math.Abs(above.Left-box.Left)<h*frame.Height/frame.Width)
    prior!.Add(row);
   else blocks.Add([row]);
  }
  var cells=new List<PanelCell>();
  foreach(var block in blocks)
  {
   var box=block.Select(l=>l.Box!.Value).Aggregate((a,b)=>a.Union(b));
   double height=block.Select(l=>l.LineHeight??l.Box!.Value.Bottom-l.Box.Value.Top).Min();
   var peers=rows.Where(l=>!block.Contains(l)).Select(l=>l.Box!.Value).ToArray();
   var measuredWords=block.SelectMany(line=>line.Words??[]).Where(word=>!KnownMissionIcon(word,block.First(line=>line.Words?.Contains(word)==true),reading)).ToArray();
   if(measuredWords.Length>0)
   {
    var words=measuredWords.Select(word=>word.Box).Aggregate((a,b)=>a.Union(b));
    bool nativeNeighbor=block.Any(line=>line.Words?.Any(word=>KnownMissionIcon(word,line,reading))==true)
        ||rows.Any(line=>MapFieldText.NumericToken(line.Text)&&line.Box is {} peer&&peer.Bottom>box.Top&&peer.Top<box.Bottom);
    // OCR can report a full line but only locate a subset of its words. Do not expose
    // the omitted source letters, except where a known native icon/number shares the row.
    box=nativeNeighbor?new(words.Left,Math.Min(box.Top,words.Top),words.Right,Math.Max(box.Bottom,words.Bottom)):box.Union(words);
   }
   double top=Math.Max(0,box.Top-Math.Max(2d/frame.Height,height*.28)),bottom=Math.Min(1,box.Bottom+Math.Max(3d/frame.Height,height*.45));
   double left=Math.Max(0,box.Left-height*frame.Height/frame.Width*.24);
   double right=Math.Min(1,box.Right+height*frame.Height/frame.Width*.32);
   foreach(var peer in peers)
   {
    if(peer.Right>box.Left&&peer.Left<box.Right){
     if(peer.Bottom<=box.Top)top=Math.Max(top,(box.Top+peer.Bottom)/2);
     if(peer.Top>=box.Bottom)bottom=Math.Min(bottom,(box.Bottom+peer.Top)/2);
    }
    if(peer.Bottom>box.Top&&peer.Top<box.Bottom){
     if(peer.Right<=box.Left)left=Math.Max(left,(box.Left+peer.Right)/2);
     if(peer.Left>=box.Right)right=Math.Min(right,(box.Right+peer.Left)/2);
    }
   }
   var color=NoticeBackground(frame,box);
   string text=string.Join(' ',block.Select(l=>Regex.Replace(l.Text,@"^[JL]\s+(?=(?:Jason|Lucia) only$)","",RegexOptions.IgnoreCase)));
   bool heading=MapHeading(text);
   cells.Add(new(text,"",new(left,top,right,bottom),$"#{color[0]:X2}{color[1]:X2}{color[2]:X2}","#FFFFFF",
       fontPixels/frame.Height??height,Heading:heading));
  }
  return new(frame.Width,frame.Height,"map",null,cells);
 }

 internal static PanelLayout MaskMapText(PanelLayout panel)
 {
  var factor=Math.Min(1,Math.Min(1280d/panel.Width,720d/panel.Height));
  var mask=Frame.Blank(Math.Max(1,(int)Math.Ceiling(panel.Width*factor)),Math.Max(1,(int)Math.Ceiling(panel.Height*factor)));
  foreach(var cell in panel.Cells.Where(c=>!string.IsNullOrWhiteSpace(c.Text)))
   SpatialText.Fill(mask,cell.Box,Convert.FromHexString(cell.Background.AsSpan(1)));
  return panel with{Image=SpatialText.Png(mask,true,1280,720)};
 }

 public static PanelLayout BuildMap(Frame frame,Reading reading)
 {
  reading=MapFieldText.Split(reading);
  var featureRows=reading.Lines.Where(l=>l.Box is not null&&l.Text.Trim().Equals("FEATURES",StringComparison.OrdinalIgnoreCase)).ToArray();
  reading=new Reading(reading.Lines.Where(l=>!MapFieldText.NumericToken(l.Text)||l.Box is not {} v||!featureRows.Any(label=>label.Box is {} b&&v.Left>b.Right&&(v.Right-v.Left)*frame.Width<(v.Bottom-v.Top)*frame.Height*3&&Math.Abs((v.Top+v.Bottom-b.Top-b.Bottom)/2)<Math.Max(v.Bottom-v.Top,b.Bottom-b.Top))));var pictograms=Icons(frame,reading);var valid=reading.Lines.Where(l=>l.Box is not null).OrderBy(l=>l.Box!.Value.Top).ToArray();pictograms=pictograms.Concat(UnreadFieldSymbols(frame,valid,pictograms)).ToArray();var weights=valid.SelectMany(l=>l.Words??[]).Where(w=>!Symbol(frame,w)).Select(w=>Stroke(frame,w)).Where(v=>v>0).Order().ToArray();double normal=weights.Length==0?1:weights[(weights.Length-1)/3];
  var blocks=new List<List<TextLine>>();foreach(var line in valid){bool title=MapHeading(line.Text);var prior=blocks.LastOrDefault();var last=prior?.Last();bool previousTitle=last is not null&&MapHeading(last.Text);double h=line.LineHeight??line.Box!.Value.Bottom-line.Box.Value.Top;bool join=MapFieldText.Role(line.Text).Length==0&&MapFieldText.Role(last?.Text??"").Length==0&&last is not null&&!title&&!previousTitle&&line.Box!.Value.Top-last.Box!.Value.Bottom<h*.9&&!Regex.IsMatch(last.Text,@"[.!?]$")&&line.Box.Value.Top>=last.Box.Value.Top;if(join)prior!.Add(line);else blocks.Add([line]);}
  var cells=new List<PanelCell>();foreach(var block in blocks){var box=block.Select(l=>l.Box!.Value).Aggregate((a,b)=>a.Union(b));bool title=block.All(l=>MapHeading(l.Text));var runs=new List<StyledRun>();foreach(var line in block){if(runs.Count>0)runs.Add(new(" "));var words=MapWords(frame,line,reading);foreach(var word in words.Concat(pictograms.Where(b=>Math.Abs((b.Top+b.Bottom-line.Box!.Value.Top-line.Box.Value.Bottom)/2)<(line.LineHeight??line.Box.Value.Bottom-line.Box.Value.Top)*.75).Select(b=>new TextWord("",b))).OrderBy(w=>w.Box.Left)){if(runs.Count>0)runs.Add(new(" "));if(word.Text.Length==0||Symbol(frame,word)||KnownMissionIcon(word,line,reading)){runs.Add(new("",SourceIcon:word.Box));continue;}runs.Add(new(word.Text,title||normal>0&&Stroke(frame,word)>normal*1.35+.008));}}
   if(MapFieldText.Role(block[0].Text)=="field-value"){var allWords=block.SelectMany(l=>l.Words??[]).ToArray();var badge=allWords.LastOrDefault(w=>Regex.IsMatch(w.Text,@"^[bB¢₿฿]$"));if(badge is null&&allWords.LastOrDefault() is {} tail&&tail.Text.Any(char.IsDigit)&&Regex.IsMatch(tail.Text,@"[bB¢₿฿]$"))badge=new(tail.Text[^1..],tail.Box with{Left=Math.Max(tail.Box.Left,tail.Box.Right-(tail.Box.Bottom-tail.Box.Top)*frame.Height/frame.Width*1.1)});runs.Clear();runs.Add(new(Regex.Replace(string.Join(" ",block.Select(l=>l.Text)),@"\s*[bB¢₿฿]$","")));if(badge is not null)runs.Add(new("",SourceIcon:badge.Box));}
   var color=SpatialText.Sample(frame,box);var bg="#161C28";var foreground=MapFieldText.Role(block[0].Text)=="field-value"?SpatialText.Ink(frame,box,color):"#FFFFFF";if(foreground=="#20232A")foreground="#FFFFFF";var h=block.Select(l=>l.LineHeight??l.Box!.Value.Bottom-l.Box.Value.Top).Order().ElementAt(block.Count/2);cells.Add(new(StyledAreaText.Encode(runs),"",box,bg,foreground,h,Heading:title,Runs:runs,Role:MapFieldText.Role(block[0].Text)));}
  return new(frame.Width,frame.Height,"map",null,cells);
 }
 private static IReadOnlyList<TextWord> MapWords(Frame frame,TextLine line,Reading reading)
 {
   string complete=MapTextPieces.CleanRow(line.Text);
   if(line.Words is not {Count:>0} words)return [new(complete,line.Box!.Value)];
   if(words.Any(w=>Symbol(frame,w)||KnownMissionIcon(w,line,reading)))return words;
   string measured=string.Join(" ",words.OrderBy(w=>w.Box.Left).Select(w=>w.Text));
   return TextMatch.Normalize(measured)==TextMatch.Normalize(complete)?words:[new(complete,line.Box!.Value)];
 }
 public static string? Ready(string source){var plain=StyledAreaText.Plain(source).Trim();string? value=plain.ToUpperInvariant() switch{"SAVE FOR THE FUTURE"=>"ادّخر للمستقبل","NOLA - OCEAN BEACH" or "NOLA – OCEAN BEACH"=>"نولا – شاطئ المحيط","ALL KEY VALUABLES FOUND"=>"تم العثور على جميع المقتنيات الثمينة","SABER SHIPPING FACILITY"=>"منشأة سيبر للشحن","ROCKRIDGE LAB"=>"مختبر روكريدج","TAKE OUT KITTY LITTER"=>"التخلّص من «كيتي ليتر»","NO VEHICLE TO SELL"=>"لا توجد مركبة للبيع","$ NO VEHICLE TO SELL"=>"لا توجد مركبة للبيع","MEET WITH ABE"=>"لقاء آبي","CATCH A BIGGER FISH"=>"اصطد سمكة أكبر",_=>ControlPrompts.Ready(plain)};if(value is not null)return StyledAreaText.IsStyled(source)?StyledAreaText.Encode(new[]{new StyledRun(value,true)}.Concat(StyledAreaText.Decode(source).Where(r=>r.SourceIcon is not null))):value;if(Regex.IsMatch(plain,@"^PAY\s*['’]?N['’]?\s*SP(?:RAY|UY)\s*[-–]",RegexOptions.IgnoreCase))value="ورشة باي إن سبراي";else if(Regex.IsMatch(plain,@"^XERO GAS\s*[-–]",RegexOptions.IgnoreCase))value="محطة زيرو غاز";else if(Regex.IsMatch(plain,@"^XERO FOOD MART\s*[-–]",RegexOptions.IgnoreCase))value="متجر زيرو";if(value is null)return null;var suffix=plain.Split(['-','–']).Last().Trim();if(!suffix.Equals("SOUTHWIND",StringComparison.OrdinalIgnoreCase)&&!suffix.Equals("PORT GELLHORN",StringComparison.OrdinalIgnoreCase))return null;value+=suffix.Equals("SOUTHWIND",StringComparison.OrdinalIgnoreCase)?" – ساوثويند":suffix.Equals("PORT GELLHORN",StringComparison.OrdinalIgnoreCase)?" – بورت غيلهورن":"";return StyledAreaText.IsStyled(source)?StyledAreaText.Encode([new(value,true)]):value;}
 public static PanelCell Translated(PanelCell source,string value){if(!StyledAreaText.IsStyled(source.Source))return source with{Text=value};try{var runs=StyledAreaText.Decode(value,source.Runs);return source with{Text=string.Concat(runs.Select(r=>r.Text)),Runs=runs};}catch{return source with{Text="",Runs=source.Runs};}}
 static byte[] Around(Frame f,TextBox b)=>SpatialText.Sample(f,new(Math.Max(0,b.Left-.02),Math.Max(0,b.Top-.02),Math.Min(1,b.Right+.02),Math.Min(1,b.Bottom+.02)));
 // The general colour sampler quantizes white 255 to 248 for stable phone
 // grouping. Source-card erasure needs the actual colour, or each removed word
 // leaves a visible grey rectangle. Keep this refinement local to notifications.
 static byte[] NoticeBackground(Frame frame,TextBox word){
  var box=new TextBox(Math.Max(0,word.Left-.02),Math.Max(0,word.Top-.02),Math.Min(1,word.Right+.02),Math.Min(1,word.Bottom+.02));var approximate=SpatialText.Sample(frame,box);var colors=new Dictionary<int,int>();
  for(int row=0;row<7;row++)for(int col=0;col<7;col++){int x=Math.Clamp((int)((box.Left+(box.Right-box.Left)*(col+.5)/7)*frame.Width),0,frame.Width-1),y=Math.Clamp((int)((box.Top+(box.Bottom-box.Top)*(row+.5)/7)*frame.Height),0,frame.Height-1),n=y*frame.Stride+x*4;int r=frame.Pixels[n+2],g=frame.Pixels[n+1],b=frame.Pixels[n];if(Math.Max(Math.Abs(r-approximate[0]),Math.Max(Math.Abs(g-approximate[1]),Math.Abs(b-approximate[2])))>24)continue;int key=r<<16|g<<8|b;colors[key]=colors.GetValueOrDefault(key)+1;}
  if(colors.Count==0)return approximate;int mode=colors.MaxBy(c=>c.Value).Key;return [(byte)(mode>>16),(byte)(mode>>8),(byte)mode];
 }
 public static Frame Clean(Frame frame,Reading reading,bool light)
 {
  var result=new Frame((byte[])frame.Pixels.Clone(),frame.Width,frame.Height,frame.Stride);foreach(var line in reading.Lines){if(line.Words is {Count:>0})foreach(var word in line.Words.Where(w=>!Symbol(frame,w)))SpatialText.Fill(result,word.Box,light?NoticeBackground(frame,word.Box):Around(frame,word.Box));else if(line.Box is {} b)SpatialText.Fill(result,b,light?NoticeBackground(frame,b):SpatialText.Sample(frame,b));}
  if(!light){SpatialText.Fill(result,new(0,0,1,1),MapBackground);return result;}
  // Keep the connected card surface, not every similarly coloured road or
  // blue scenery pixel nearby. Horizontal spans preserve avatars and badges
  // inside the card while retaining its rounded corners and speech tail.
  var area=reading.Box??new TextBox(0,0,1,1);double pad=reading.Lines.Select(l=>l.LineHeight??.035).DefaultIfEmpty(.035).Max()*2.5;var background=SpatialText.Sample(frame,area);
  var surface=new bool[frame.Width*frame.Height];
  int x0=Math.Max(0,(int)((area.Left-pad)*frame.Width)),x1=Math.Min(frame.Width,(int)Math.Ceiling((area.Right+pad)*frame.Width)),y0=Math.Max(0,(int)((area.Top-pad)*frame.Height)),y1=Math.Min(frame.Height,(int)Math.Ceiling((area.Bottom+pad)*frame.Height));
  for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++){int n=y*frame.Stride+x*4;surface[y*frame.Width+x]=Math.Max(Math.Abs(frame.Pixels[n+2]-background[0]),Math.Max(Math.Abs(frame.Pixels[n+1]-background[1]),Math.Abs(frame.Pixels[n]-background[2])))<24;}
  var left=new int[frame.Height];var right=new int[frame.Height];Array.Fill(left,frame.Width);Array.Fill(right,-1);int best=0;var l=new int[frame.Height];var r=new int[frame.Height];var pending=new Stack<int>();
  for(int start=0;start<surface.Length;start++){
   if(!surface[start])continue;pending.Push(start);surface[start]=false;Array.Fill(l,frame.Width);Array.Fill(r,-1);int count=0;bool touchesText=false;
   while(pending.TryPop(out int at)){int x=at%frame.Width,y=at/frame.Width;l[y]=Math.Min(l[y],x);r[y]=Math.Max(r[y],x);count++;if(x>=area.Left*frame.Width&&x<=area.Right*frame.Width&&y>=area.Top*frame.Height&&y<=area.Bottom*frame.Height)touchesText=true;for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){int nx=x+dx,ny=y+dy;if(nx<0||nx>=frame.Width||ny<0||ny>=frame.Height)continue;int next=ny*frame.Width+nx;if(surface[next]){surface[next]=false;pending.Push(next);}}}
   if(touchesText&&count>best){best=count;Array.Copy(l,left,l.Length);Array.Copy(r,right,r.Length);}
  }
  for(int y=0;y<frame.Height;y++)for(int x=0;x<frame.Width;x++)result.Pixels[y*result.Stride+x*4+3]=(byte)(x>=left[y]&&x<=right[y]?255:0);
  return result;
 }
 public static PanelLayout Notification(Frame frame,Reading reading,PanelLayout panel){
  var clean=Clean(frame,reading,true);var cells=panel.Cells.Select(c=>{var text=TextMatch.Normalize(c.Source);var lines=reading.Lines.Where(l=>l.Box is not null&&text.Contains(TextMatch.Normalize(l.Text),StringComparison.Ordinal)).ToArray();if(lines.Length==0)return c with{Foreground=c.Foreground=="#20232A"?"#182030":c.Foreground,Bubble=false};var raw=lines.Select(l=>l.Box!.Value).Aggregate((a,b)=>a.Union(b));return c with{Foreground=c.Foreground=="#20232A"?"#182030":c.Foreground,Bubble=false,Box=c.Box with{Left=Math.Max(c.Box.Left,raw.Left-.01),Top=Math.Max(c.Box.Top,raw.Top-.01),Bottom=c.Heading?Math.Min(c.Box.Bottom,raw.Bottom+.02):c.Box.Bottom}};}).ToArray();
  return panel with{Kind="notification",Image=SpatialText.Png(clean,true,2048,2048),Cells=cells};
 }
 // Money does not require translation. Retain the entire measured GOAL number strip,
 // including zeros, punctuation and the source currency badge even when OCR stops early.
 public static TextBox? NativeGoalValue(Frame frame,Reading reading){
  var rows=MapFieldText.Split(reading).Lines;var label=rows.FirstOrDefault(l=>l.Box is not null&&l.Text.Trim().Equals("GOAL",StringComparison.OrdinalIgnoreCase));if(label?.Box is not {} b)return null;
  double h=label.LineHeight??b.Bottom-b.Top;var value=rows.Where(l=>l!=label&&l.Box is {} v&&v.Left>b.Right&&MapFieldText.NumericToken(l.Text)&&Math.Abs((v.Top+v.Bottom-b.Top-b.Bottom)/2)<h).OrderBy(l=>l.Box!.Value.Left).FirstOrDefault();
  double from=value?.Box?.Left??Math.Max(.3,b.Right+.04);int left=frame.Width,right=-1,top=frame.Height,bottom=-1,count=0;
  for(int y=Math.Max(0,(int)((b.Top-h*.2)*frame.Height));y<Math.Min(frame.Height,(b.Bottom+h*.2)*frame.Height);y++)for(int x=Math.Max(0,(int)(from*frame.Width)-2);x<frame.Width*.995;x++){int n=y*frame.Stride+x*4;int r=frame.Pixels[n+2],g=frame.Pixels[n+1],blue=frame.Pixels[n];if(Math.Min(r,Math.Min(g,blue))>175||Math.Max(r,Math.Max(g,blue))>150&&Math.Max(r,Math.Max(g,blue))-Math.Min(r,Math.Min(g,blue))>65){left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);count++;}}
  if(count<12||right-left<h*frame.Height*2)return null;return new TextBox(Math.Max(0,left-1)/(double)frame.Width,Math.Max(0,top-1)/(double)frame.Height,Math.Min(frame.Width,right+2)/(double)frame.Width,Math.Min(frame.Height,bottom+2)/(double)frame.Height);
 }
 public static PanelLayout ArrangeMap(Frame frame,Reading reading,PanelLayout panel,int? canvasWidth=null,int? canvasHeight=null,double? fontOverride=null,int opacity=100)
 {
  var cells=new List<PanelCell>();var nativeValues=new List<(TextBox Source,int X,int Y,int Width,int Height)>();var icons=new List<(TextBox Source,int X,int Y,int Size)>();double cursor=0;var placed=new HashSet<PanelCell>();var content=reading.Box??new TextBox(0,0,1,1);double cardLeft=canvasWidth is not null?8:Math.Max(0,content.Left*panel.Width-6),cardRight=canvasWidth is {} cw?Math.Max(24,cw-8):Math.Min(panel.Width,content.Right*panel.Width+6);
  foreach(var block in panel.Cells){
   if(block.Text.Length==0||placed.Contains(block))continue;
   if(block.Role.Length>0){
    bool SameRow(PanelCell a,PanelCell b)=>Math.Abs((a.Box.Top+a.Box.Bottom-b.Box.Top-b.Box.Bottom)/2)<Math.Max(a.LineHeight,b.LineHeight)*.8;
    var label=block.Role=="field-label"?block:panel.Cells.FirstOrDefault(c=>c.Role=="field-label"&&SameRow(c,block));
    var value=block.Role=="field-value"?block:panel.Cells.FirstOrDefault(c=>c.Role=="field-value"&&SameRow(c,block));
    var row=new[]{label,value}.OfType<PanelCell>().Where(c=>!placed.Contains(c)).ToArray();if(row.Length==0)row=[block];
    double f=fontOverride??Math.Max(10,row.Max(c=>c.LineHeight)*panel.Height),rh=f*1.7,y0=Math.Max(cursor,canvasWidth is not null?8:row.Min(c=>c.Box.Top)*panel.Height),mid=(cardLeft+cardRight)/2;
    TextBox? native=canvasWidth is not null&&label is not null&&value is not null&&StyledAreaText.Plain(label.Source).Trim().Equals("GOAL",StringComparison.OrdinalIgnoreCase)?NativeGoalValue(frame,reading):null;
    if(native is {} strip){double ratio=(strip.Right-strip.Left)*frame.Width/((strip.Bottom-strip.Top)*frame.Height),w=Math.Min(mid-4-cardLeft,f*1.25*ratio),nh=w/ratio;nativeValues.Add((strip,(int)(cardLeft+(mid-4-cardLeft-w)/2),(int)(y0+(rh-nh)/2),Math.Max(1,(int)Math.Round(w)),Math.Max(1,(int)Math.Round(nh))));}
    foreach(var item in row){placed.Add(item);double l=item.Role=="field-value"?cardLeft:mid+4,r=item.Role=="field-value"?mid-4:cardRight;var placedCell=item with{Box=new(l/panel.Width,y0/panel.Height,r/panel.Width,(y0+rh)/panel.Height),LineHeight=f/panel.Height,Heading=item.Role=="field-label"};if(native is not null&&item==value)placedCell=placedCell with{Text="",Runs=[],Role="field-native"};cells.Add(placedCell);}
    int symbolIndex=0;foreach(var symbol in row.Where(c=>native is null||c!=value).SelectMany(c=>c.Runs??[]).Where(r=>r.SourceIcon is not null)){icons.Add((symbol.SourceIcon!.Value,(int)(cardLeft+symbolIndex++*f*1.4),(int)y0,(int)(f*1.15)));}
    cursor=y0+rh+f*.3;continue;
   }
   double font=fontOverride??Math.Max(8,block.LineHeight*panel.Height),lineHeight=font*1.65,left=cardLeft,right=cardRight,x=right,y=Math.Max(cursor,canvasWidth is not null?8:block.Box.Top*panel.Height);var runs=block.Runs??[new StyledRun(block.Text,block.Heading)];string pending="";bool bold=false;double runRight=x;
   void Flush(){if(pending.Length==0)return;cells.Add(new(block.Source,pending,new(x/panel.Width,y/panel.Height,runRight/panel.Width,(y+lineHeight)/panel.Height),block.Background,block.Foreground,font/panel.Height,Heading:bold));pending="";runRight=x;}
   foreach(var run in runs){
    if(run.SourceIcon is {} icon){Flush();double size=font*1.15;if(x-size<left){x=right;y+=lineHeight;}icons.Add((icon,(int)Math.Max(0,x-size),(int)y,(int)size));x-=size+font*.3;runRight=x;continue;}
    foreach(var word in run.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries)){double wordWidth=Math.Min(right-left,Math.Max(font,word.Length*font*.57+font*.3));if(x-wordWidth<left){Flush();x=right;y+=lineHeight;runRight=x;}if(pending.Length>0&&bold!=run.Bold){Flush();runRight=x;}if(pending.Length==0){bold=run.Bold;runRight=x;}x-=wordWidth;pending+=(pending.Length>0?" ":"")+word;}
   }
   Flush();cursor=y+lineHeight+font*.35;
  }
  if(cells.Count==0)return panel with{Image=null,Cells=[]};
  double needed=cells.Max(c=>c.Box.Bottom)*panel.Height+8;
  if(canvasHeight is {} limit&&needed>limit&&fontOverride is {} selected&&selected>6.1)return ArrangeMap(frame,reading,panel,canvasWidth,canvasHeight,Math.Max(6,selected*Math.Min(.9,limit/needed)),opacity);
  int offsetX=(int)Math.Floor(cardLeft),offsetY=Math.Max(0,(int)Math.Floor(cells.Min(c=>c.Box.Top)*panel.Height)-6),width=Math.Max(16,(int)Math.Ceiling(cardRight)-offsetX),height=Math.Max(16,(int)Math.Ceiling(Math.Max(cells.Max(c=>c.Box.Bottom)*panel.Height,icons.Count>0?icons.Max(i=>i.Y+i.Size):0))-offsetY+6);
  if(canvasWidth is {} fixedWidth){offsetX=offsetY=0;width=Math.Max(24,fixedWidth);height=Math.Max(16,canvasHeight??height);}
  var clean=Frame.Blank(width,height);SpatialText.Fill(clean,new(0,0,1,1),MapBackground);
  if(canvasWidth is not null)for(int n=3;n<clean.Pixels.Length;n+=4)clean.Pixels[n]=(byte)(Math.Clamp(opacity,0,100)*255/100);
  foreach(var (source,sourceX,sourceY,size) in icons){int x=sourceX-offsetX,y=sourceY-offsetY;var background=Around(frame,source);int iw=Math.Max(1,(int)((source.Right-source.Left)*frame.Width)),ih=Math.Max(1,(int)((source.Bottom-source.Top)*frame.Height));for(int yy=Math.Max(0,-y);yy<size&&y+yy<clean.Height;yy++)for(int xx=Math.Max(0,-x);xx<size&&x+xx<clean.Width;xx++){int src=Math.Clamp((int)(source.Top*frame.Height)+yy*ih/Math.Max(1,size),0,frame.Height-1)*frame.Stride+Math.Clamp((int)(source.Left*frame.Width)+xx*iw/Math.Max(1,size),0,frame.Width-1)*4;int dst=(y+yy)*clean.Stride+(x+xx)*4;if(Math.Max(Math.Abs(frame.Pixels[src+2]-background[0]),Math.Max(Math.Abs(frame.Pixels[src+1]-background[1]),Math.Abs(frame.Pixels[src]-background[2])))>60){Array.Copy(frame.Pixels,src,clean.Pixels,dst,4);clean.Pixels[dst+3]=255;}}}
  foreach(var (source,sourceX,sourceY,tw,th) in nativeValues){int x=sourceX-offsetX,y=sourceY-offsetY;var bg=Around(frame,source);int iw=Math.Max(1,(int)Math.Round((source.Right-source.Left)*frame.Width)),ih=Math.Max(1,(int)Math.Round((source.Bottom-source.Top)*frame.Height));for(int yy=0;yy<th&&y+yy<clean.Height;yy++)for(int xx=0;xx<tw&&x+xx<clean.Width;xx++){if(x+xx<0||y+yy<0)continue;int src=Math.Clamp((int)Math.Round(source.Top*frame.Height)+yy*ih/th,0,frame.Height-1)*frame.Stride+Math.Clamp((int)Math.Round(source.Left*frame.Width)+xx*iw/tw,0,frame.Width-1)*4,dst=(y+yy)*clean.Stride+(x+xx)*4;if(Math.Max(Math.Abs(frame.Pixels[src+2]-bg[0]),Math.Max(Math.Abs(frame.Pixels[src+1]-bg[1]),Math.Abs(frame.Pixels[src]-bg[2])))>40){Array.Copy(frame.Pixels,src,clean.Pixels,dst,4);clean.Pixels[dst+3]=255;}}}
  var fitted=cells.Select(c=>c with{Box=new((c.Box.Left*panel.Width-offsetX)/width,(c.Box.Top*panel.Height-offsetY)/height,(c.Box.Right*panel.Width-offsetX)/width,(c.Box.Bottom*panel.Height-offsetY)/height),LineHeight=c.LineHeight*panel.Height/height}).ToArray();
  return panel with{Width=width,Height=height,Image=SpatialText.Png(clean,true,2048,2048),Cells=fitted.Length<=24?fitted:fitted.Take(23).Append(fitted[23] with{Text=string.Join(" ",fitted.Skip(23).Select(c=>c.Text)),Box=fitted.Skip(23).Select(c=>c.Box).Aggregate((a,b)=>a.Union(b))}).ToArray()};
 }
}
