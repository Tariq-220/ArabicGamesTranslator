// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;
/// <summary>Keep source card geometry, measured emphasis and icons; send no images to the translator.</summary>
public static class SourceCardLayout
{
 static bool Colorful(Frame f,TextBox b){int count=0;for(int y=(int)(b.Top*f.Height);y<b.Bottom*f.Height;y+=2)for(int x=(int)(b.Left*f.Width);x<b.Right*f.Width;x+=2){var c=SpatialText.Pixel(f,x,y);if(c.Max()-c.Min()>65)count++;}return count>=3;}
 static bool Symbol(Frame f,TextWord w)=>w.Text is "$" or "&"||w.Text.Length<=2&&Colorful(f,w.Box);
 static double Stroke(Frame f,TextWord word){var bg=SpatialText.Sample(f,word.Box);var runs=new List<int>();int h=Math.Max(1,(int)((word.Box.Bottom-word.Box.Top)*f.Height));for(int y=(int)(word.Box.Top*f.Height);y<word.Box.Bottom*f.Height;y++){int n=0;for(int x=(int)(word.Box.Left*f.Width);x<word.Box.Right*f.Width;x++){var c=SpatialText.Pixel(f,x,y);if(c.Zip(bg,(a,b)=>Math.Abs(a-b)).Max()>65)n++;else if(n>0){if(n<h*.4)runs.Add(n);n=0;}}if(n>0&&n<h*.4)runs.Add(n);}return runs.Count<3?0:runs.Order().ElementAt(runs.Count/3)/(double)h;}
 // Colored pictograms may have no OCR word at all. Keep only compact components
 // next to a measured text row, excluding the recognized letters themselves.
 static IReadOnlyList<TextBox> Icons(Frame frame,Reading reading)
 {
  var mask=new bool[frame.Width*frame.Height];var excluded=new bool[mask.Length];var rows=reading.Lines.Where(l=>l.Box is not null).ToArray();
  foreach(var word in rows.SelectMany(l=>l.Words??[]))for(int y=Math.Max(0,(int)(word.Box.Top*frame.Height)-1);y<Math.Min(frame.Height,word.Box.Bottom*frame.Height+1);y++)for(int x=Math.Max(0,(int)(word.Box.Left*frame.Width)-1);x<Math.Min(frame.Width,word.Box.Right*frame.Width+1);x++)excluded[y*frame.Width+x]=true;
  foreach(var row in rows){var b=row.Box!.Value;double h=(row.LineHeight??b.Bottom-b.Top)*frame.Height;int top=Math.Max(0,(int)(b.Top*frame.Height-h*.35)),bottom=Math.Min(frame.Height,(int)(b.Bottom*frame.Height+h*.35));
   for(int y=top;y<bottom;y++)for(int x=Math.Max(0,(int)(b.Left*frame.Width-h*2.2));x<Math.Min(frame.Width,b.Right*frame.Width+h*2.2);x++){
    if(excluded[y*frame.Width+x])continue;
    int n=y*frame.Stride+x*4;int r=frame.Pixels[n+2],g=frame.Pixels[n+1],blue=frame.Pixels[n];if(Math.Max(r,Math.Max(g,blue))-Math.Min(r,Math.Min(g,blue))>70&&Math.Max(r,Math.Max(g,blue))>125)mask[y*frame.Width+x]=true;
   }
  }
  var icons=new List<TextBox>();for(int start=0;start<mask.Length&&icons.Count<12;start++){if(!mask[start])continue;var pending=new Stack<int>();pending.Push(start);mask[start]=false;int l=frame.Width,t=frame.Height,r=0,b=0,count=0;while(pending.TryPop(out var at)){int x=at%frame.Width,y=at/frame.Width;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);count++;void Add(int n){if(mask[n]){mask[n]=false;pending.Push(n);}}if(x>0)Add(at-1);if(x+1<frame.Width)Add(at+1);if(y>0)Add(at-frame.Width);if(y+1<frame.Height)Add(at+frame.Width);}
   double h=rows.Select(row=>(row.LineHeight??row.Box!.Value.Bottom-row.Box.Value.Top)*frame.Height).DefaultIfEmpty(20).Average();if(count>=6&&r-l>=3&&b-t>=3&&r-l<=h*2.2&&b-t<=h*2.2)icons.Add(new(Math.Max(0,l-1)/(double)frame.Width,Math.Max(0,t-1)/(double)frame.Height,Math.Min(frame.Width,r+2)/(double)frame.Width,Math.Min(frame.Height,b+2)/(double)frame.Height));
  }return icons;
 }
 static bool KnownMissionIcon(TextWord word,TextLine line,Reading reading)=>word==line.Words?.FirstOrDefault()&&Regex.IsMatch(line.Text,@"^[JL]\s+(?:Jason|Lucia) only$",RegexOptions.IgnoreCase)||word.Text=="J"&&word==line.Words?.LastOrDefault()&&Regex.IsMatch(reading.Text,@"\btracked vehicles\s*&\s*J\s*$",RegexOptions.IgnoreCase)||word.Text=="n"&&word==line.Words?.FirstOrDefault()&&Regex.IsMatch(line.Text,@"^n MEET DRE'QU[ÅA]N$",RegexOptions.IgnoreCase);
 public static PanelLayout BuildMap(Frame frame,Reading reading)
 {
  var pictograms=Icons(frame,reading);var valid=reading.Lines.Where(l=>l.Box is not null).OrderBy(l=>l.Box!.Value.Top).ToArray();var weights=valid.SelectMany(l=>l.Words??[]).Where(w=>!Symbol(frame,w)).Select(w=>Stroke(frame,w)).Where(v=>v>0).Order().ToArray();double normal=weights.Length==0?1:weights[(weights.Length-1)/3];
  var blocks=new List<List<TextLine>>();foreach(var line in valid){bool title=line.Text.Any(char.IsLetter)&&line.Text.Where(char.IsLetter).All(char.IsUpper);var prior=blocks.LastOrDefault();var last=prior?.Last();bool previousTitle=last is not null&&last.Text.Any(char.IsLetter)&&last.Text.Where(char.IsLetter).All(char.IsUpper);double h=line.LineHeight??line.Box!.Value.Bottom-line.Box.Value.Top;bool join=last is not null&&!title&&!previousTitle&&line.Box!.Value.Top-last.Box!.Value.Bottom<h*.9&&!Regex.IsMatch(last.Text,@"[.!?]$")&&line.Box.Value.Top>=last.Box.Value.Top;if(join)prior!.Add(line);else blocks.Add([line]);}
  var cells=new List<PanelCell>();foreach(var block in blocks){var box=block.Select(l=>l.Box!.Value).Aggregate((a,b)=>a.Union(b));bool title=block.All(l=>l.Text.Any(char.IsLetter)&&l.Text.Where(char.IsLetter).All(char.IsUpper));var runs=new List<StyledRun>();foreach(var line in block){if(runs.Count>0)runs.Add(new(" "));if(line.Words is not {Count:>0}){runs.Add(new(MapTextPieces.CleanRow(line.Text),title));continue;}foreach(var word in line.Words.Concat(pictograms.Where(b=>Math.Abs((b.Top+b.Bottom-line.Box!.Value.Top-line.Box.Value.Bottom)/2)<(line.LineHeight??line.Box.Value.Bottom-line.Box.Value.Top)*.75).Select(b=>new TextWord("",b))).OrderBy(w=>w.Box.Left)){if(runs.Count>0)runs.Add(new(" "));if(word.Text.Length==0||Symbol(frame,word)||KnownMissionIcon(word,line,reading)){runs.Add(new("",SourceIcon:word.Box));continue;}runs.Add(new(word.Text,title||normal>0&&Stroke(frame,word)>normal*1.35+.008));}}
   var color=SpatialText.Sample(frame,box);var bg=$"#{color[0]:X2}{color[1]:X2}{color[2]:X2}";var h=block.Select(l=>l.LineHeight??l.Box!.Value.Bottom-l.Box.Value.Top).Order().ElementAt(block.Count/2);cells.Add(new(StyledAreaText.Encode(runs),"",box,bg,"#FFFFFF",h,Heading:title,Runs:runs));}
  return new(frame.Width,frame.Height,"map",null,cells);
 }
 public static string? Ready(string source){var plain=StyledAreaText.Plain(source);string? value=null;if(Regex.IsMatch(plain,@"^PAY\s*['’]?N['’]?\s*SP(?:RAY|UY)\s*[-–]",RegexOptions.IgnoreCase))value="ورشة باي إن سبراي";else if(Regex.IsMatch(plain,@"^XERO GAS\s*[-–]",RegexOptions.IgnoreCase))value="محطة زيرو غاز";else if(Regex.IsMatch(plain,@"^XERO FOOD MART\s*[-–]",RegexOptions.IgnoreCase))value="متجر زيرو";if(value is null)return null;var suffix=plain.Split(['-','–']).Last().Trim();if(!suffix.Equals("SOUTHWIND",StringComparison.OrdinalIgnoreCase)&&!suffix.Equals("PORT GELLHORN",StringComparison.OrdinalIgnoreCase))return null;value+=suffix.Equals("SOUTHWIND",StringComparison.OrdinalIgnoreCase)?" – ساوثويند":suffix.Equals("PORT GELLHORN",StringComparison.OrdinalIgnoreCase)?" – بورت غيلهورن":"";return StyledAreaText.IsStyled(source)?StyledAreaText.Encode([new(value,true)]):value;}
 public static PanelCell Translated(PanelCell source,string value){if(!StyledAreaText.IsStyled(source.Source))return source with{Text=value};try{var runs=StyledAreaText.Decode(value,source.Runs);return source with{Text=string.Concat(runs.Select(r=>r.Text)),Runs=runs};}catch{return source with{Text="",Runs=source.Runs};}}
 static byte[] Around(Frame f,TextBox b)=>SpatialText.Sample(f,new(Math.Max(0,b.Left-.02),Math.Max(0,b.Top-.02),Math.Min(1,b.Right+.02),Math.Min(1,b.Bottom+.02)));
 public static Frame Clean(Frame frame,Reading reading,bool light)
 {
  var result=new Frame((byte[])frame.Pixels.Clone(),frame.Width,frame.Height,frame.Stride);foreach(var line in reading.Lines){if(line.Words is {Count:>0})foreach(var word in line.Words.Where(w=>!Symbol(frame,w)))SpatialText.Fill(result,word.Box,Around(frame,word.Box));else if(line.Box is {} b)SpatialText.Fill(result,b,SpatialText.Sample(frame,b));}
  if(!light){
   SpatialText.Fill(result,new(0,0,1,1),SpatialText.Sample(frame,reading.Box??new(0,0,1,1)));
   var symbols=Icons(frame,reading).Concat(reading.Lines.SelectMany(l=>(l.Words??[]).Where(w=>Symbol(frame,w)||KnownMissionIcon(w,l,reading)).Select(w=>w.Box))).ToArray();
   // A map card has a plain measured backdrop. Only verified symbols are copied
   // into it; unrecognized English glyphs never enter the translated image.
   foreach(var b in symbols)for(int y=Math.Max(0,(int)(b.Top*frame.Height));y<Math.Min(frame.Height,b.Bottom*frame.Height);y++)for(int x=Math.Max(0,(int)(b.Left*frame.Width));x<Math.Min(frame.Width,b.Right*frame.Width);x++)Array.Copy(frame.Pixels,y*frame.Stride+x*4,result.Pixels,y*result.Stride+x*4,4);
  }
  // Row spans of the card surface preserve its avatar/dividers and rounded contour,
  // while making the surrounding asphalt/map fully transparent.
  var area=reading.Box??new TextBox(0,0,1,1);double pad=reading.Lines.Select(l=>l.LineHeight??.035).DefaultIfEmpty(.035).Max()*2.5;var background=SpatialText.Sample(frame,area);
  for(int y=0;y<frame.Height;y++){int left=frame.Width,right=-1;for(int x=0;x<frame.Width;x++){var c=SpatialText.Pixel(frame,x,y);bool inArea=x>=Math.Max(0,(area.Left-pad)*frame.Width)&&x<=Math.Min(frame.Width,(area.Right+pad)*frame.Width)&&y>=Math.Max(0,(area.Top-pad)*frame.Height)&&y<=Math.Min(frame.Height,(area.Bottom+pad)*frame.Height);bool surface=inArea&&(light?c.Zip(background,(a,b)=>Math.Abs(a-b)).Max()<24||c[2]>150&&c[1]>75&&c[2]-c[0]>45:c.Max()<105);if(surface){left=Math.Min(left,x);right=x;}}for(int x=0;x<frame.Width;x++)result.Pixels[y*result.Stride+x*4+3]=(byte)(x>=left&&x<=right?255:0);}
  return result;
 }
 public static PanelLayout Notification(Frame frame,Reading reading,PanelLayout panel){var clean=Clean(frame,reading,true);return panel with{Kind="source-notification",Image=SpatialText.Png(clean,true)};}
 public static PanelLayout ArrangeMap(Frame frame,Reading reading,PanelLayout panel)
 {
  var clean=Clean(frame,reading,false);var cells=new List<PanelCell>();var icons=new List<(TextBox Source,int X,int Y,int Size)>();double cursor=0;var content=reading.Box??new TextBox(0,0,1,1);double cardLeft=Math.Max(0,content.Left*panel.Width-6),cardRight=Math.Min(panel.Width,content.Right*panel.Width+6);
  foreach(var block in panel.Cells){
   if(block.Text.Length==0)continue;
   double font=Math.Max(8,block.LineHeight*panel.Height),lineHeight=font*1.65,left=cardLeft,right=cardRight,x=right,y=Math.Max(cursor,block.Box.Top*panel.Height);var runs=block.Runs??[new StyledRun(block.Text,block.Heading)];string pending="";bool bold=false;double runRight=x;
   void Flush(){if(pending.Length==0)return;cells.Add(new(block.Source,pending,new(x/panel.Width,y/panel.Height,runRight/panel.Width,(y+lineHeight)/panel.Height),block.Background,block.Foreground,font/panel.Height,Heading:bold));pending="";runRight=x;}
   foreach(var run in runs){
    if(run.SourceIcon is {} icon){Flush();double size=font*1.15;if(x-size<left){x=right;y+=lineHeight;}SpatialText.Fill(clean,icon,Around(frame,icon));icons.Add((icon,(int)Math.Max(0,x-size),(int)y,(int)size));x-=size+font*.3;runRight=x;continue;}
    foreach(var word in run.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries)){double width=Math.Min(right-left,Math.Max(font,word.Length*font*.57+font*.3));if(x-width<left){Flush();x=right;y+=lineHeight;runRight=x;}if(pending.Length>0&&bold!=run.Bold){Flush();runRight=x;}if(pending.Length==0){bold=run.Bold;runRight=x;}x-=width;pending+=(pending.Length>0?" ":"")+word;}
   }
   Flush();cursor=y+lineHeight+font*.35;
  }
  int height=Math.Max(frame.Height,(int)Math.Ceiling(cursor+4));
  if(height>clean.Height){var expanded=Frame.Blank(clean.Width,height);Array.Copy(clean.Pixels,expanded.Pixels,clean.Pixels.Length);var bg=SpatialText.Sample(frame,reading.Box??new(0,0,1,1));SpatialText.Fill(expanded,new(0,clean.Height/(double)height,1,1),bg);clean=expanded;}
  foreach(var (source,x,y,size) in icons){int iw=Math.Max(1,(int)((source.Right-source.Left)*frame.Width)),ih=Math.Max(1,(int)((source.Bottom-source.Top)*frame.Height));for(int yy=0;yy<size&&y+yy<clean.Height;yy++)for(int xx=0;xx<size&&x+xx<clean.Width;xx++){int src=Math.Clamp((int)(source.Top*frame.Height)+yy*ih/Math.Max(1,size),0,frame.Height-1)*frame.Stride+Math.Clamp((int)(source.Left*frame.Width)+xx*iw/Math.Max(1,size),0,frame.Width-1)*4;int dst=(y+yy)*clean.Stride+(x+xx)*4;Array.Copy(frame.Pixels,src,clean.Pixels,dst,4);clean.Pixels[dst+3]=255;}}
  var fitted=cells.Select(c=>c with{Box=c.Box with{Top=c.Box.Top*panel.Height/height,Bottom=c.Box.Bottom*panel.Height/height},LineHeight=c.LineHeight*panel.Height/height}).ToArray();
  return panel with{Height=height,Image=SpatialText.Png(clean,true),Cells=fitted.Length<=24?fitted:fitted.Take(23).Append(fitted[23] with{Text=string.Join(" ",fitted.Skip(23).Select(c=>c.Text)),Box=fitted.Skip(23).Select(c=>c.Box).Aggregate((a,b)=>a.Union(b))}).ToArray()};
 }
}
