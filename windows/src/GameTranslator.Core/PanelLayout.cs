// SPDX-License-Identifier: AGPL-3.0-only
// Spatial phone/chat presentation inspired by VI Translator core/src/phone.rs and chat.rs (AGPL-3.0).
using System.Buffers.Binary;
using System.IO.Compression;
namespace GameTranslator.Core;

public sealed record PanelCell(string Source,string Text,TextBox Box,string Background,string Foreground,
    double LineHeight,bool Bubble=false,bool Heading=false,IReadOnlyList<StyledRun>? Runs=null,string Role="");
public sealed record PanelLayout(int Width,int Height,string Kind,string? Image,IReadOnlyList<PanelCell> Cells);

/// <summary>Keep OCR geometry and measured colours. Never flatten unrelated messages into one sentence.</summary>
public static class SpatialText
{
    public static bool IsConversation(Reading reading)
    {
        var lines=reading.Lines.Where(l=>l.Box is not null&&!string.IsNullOrWhiteSpace(l.Text)).ToArray();
        if(lines.Length<2||PhoneReadingEvidence.Incompatible(reading))return false;
        var nav=string.Join(" ",lines.Where(l=>l.Box!.Value.Top<.16).Select(l=>l.Text));
        if(System.Text.RegularExpressions.Regex.IsMatch(nav,@"\bMAP\b.*\b(?:BRIEF|PROGRESS)\b|\bBRIEF\b.*\bPROGRESS\b|^(?:SETTINGS|GRAPHICS|CONTROLS|FEATURES)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return false;
        // A light strip of map or pavement is not a phone. Require a header and message/list content.
        var top=lines.Where(l=>l.Box!.Value.Top<.22).ToArray();
        bool Message(string text){var words=text.Split(' ',StringSplitOptions.RemoveEmptyEntries);return words.Skip(1).Any(w=>w.Length>0&&char.IsLower(w[0]))||text.IndexOfAny(['!','?',',','…'])>=0||System.Text.RegularExpressions.Regex.IsMatch(text,@"^(?:Map Pin (?:Unavailable|Expired)|New messages?)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);}
        var body=lines.Where(l=>l.Box!.Value.Top>=.12&&Message(l.Text)).ToArray();
        return top.Any(l=>l.Text.Length<=65&&l.Text.Count(char.IsLetter)>=2&&l.Text.Count(char.IsLetter)>l.Text.Count(char.IsDigit)&&!System.Text.RegularExpressions.Regex.IsMatch(l.Text,@"^[NSEW\s.]+$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)&&body.Any(b=>b!=l&&b.Box!.Value.Top>=l.Box!.Value.Bottom+.015));
    }
    public static PanelLayout Build(Frame frame,Reading reading,ReadingAreaKind kind,bool includeImage=true)
    {
        bool plainMenu=kind==ReadingAreaKind.Menu&&!MenuReading.SettingsPage(reading);
        bool phoneLike=kind is ReadingAreaKind.Phone or ReadingAreaKind.Notification;
        var lines=reading.Lines.Where(l=>!string.IsNullOrWhiteSpace(l.Text)&&l.Box is not null&&(!phoneLike||l.Text.Count(char.IsLetter)>=2))
            .OrderBy(l=>l.Box!.Value.Top).ThenBy(l=>l.Box!.Value.Left).Take(64).ToList();
        var groups=new List<List<TextLine>>();
        var contact=kind==ReadingAreaKind.Phone?lines.Take(2).FirstOrDefault(l=>l.Box!.Value.Top<.35&&!l.Text.Contains(':')&&ArabicGameNames.Speaker(l.Text.Trim()) is not null):null;
        bool Header(TextLine line)=>phoneLike&&(line==contact||line.Box!.Value.Top<.16)&&!PhonePanelTracker.Body(new(line.Text,"",line.Box!.Value,"#FFFFFF","#20232A",.03));
        static double Tilt(TextLine line){var words=line.Words;if(words is not {Count:>=2})return 0;var a=words[0].Box;var b=words[^1].Box;double dx=(b.Left+b.Right-a.Left-a.Right)/2;return dx>.15?(b.Top+b.Bottom-a.Top-a.Bottom)/2/dx:0;}
        foreach(var line in lines)
        {
            var b=line.Box!.Value;var h=b.Bottom-b.Top;
            var group=groups.FindLast(g=>{
                if(Header(line)||g.Any(Header))return false;
                var last=g[^1].Box!.Value;var overlap=Math.Min(last.Right,b.Right)-Math.Max(last.Left,b.Left);
                var gap=(b.Top-last.Bottom)*frame.Height;
                double slope=Tilt(line),priorSlope=Tilt(g[^1]);
                double advance=(b.Top+b.Bottom-last.Top-last.Bottom)*.5*frame.Height;
                bool tiltedWrap=kind==ReadingAreaKind.Phone&&Math.Abs(slope)>.015&&Math.Sign(slope)==Math.Sign(priorSlope)
                    &&Math.Abs(slope-priorSlope)<=Math.Max(Math.Abs(slope),Math.Abs(priorSlope))*.75
                    &&advance>=Math.Min(line.LineHeight??h,g[^1].LineHeight??last.Bottom-last.Top)*frame.Height*.45
                    &&gap>=-Math.Min(h,last.Bottom-last.Top)*frame.Height*.65;
                return (gap>=-h*frame.Height*.2||tiltedWrap)&&gap<=Math.Max(h,last.Bottom-last.Top)*frame.Height*.65
                    &&(overlap>Math.Min(last.Right-last.Left,b.Right-b.Left)*.45
                        ||kind==ReadingAreaKind.Phone&&Math.Abs(last.Left-b.Left)*frame.Width<=Math.Max(h,last.Bottom-last.Top)*frame.Height*.85)
                    &&ColorDistance(Sample(frame,last),Sample(frame,b))<42
                    &&(kind!=ReadingAreaKind.Phone||!VisibleGapBetweenBubbles(frame,last,b))
                    // Short menu entries remain separate; wrapped paragraphs and bubbles stay together.
                    &&(phoneLike||g[^1].Text.Length>36);
            });
            if(group is null)groups.Add([line]);else group.Add(line);
        }
        var cells=new List<PanelCell>();Frame? clean=includeImage?new Frame((byte[])frame.Pixels.Clone(),frame.Width,frame.Height,frame.Stride):null;
        foreach(var g in groups.Take(24))
        {
            var b=g.Select(l=>l.Box!.Value).Aggregate((a,b)=>a.Union(b));
            var color=Sample(frame,b);var blue=color[2]-color[0]>45&&color[2]>110;
            var text=string.Join(' ',g.Select(l=>l.Text.Trim()));
            var medianH=g.Select(l=>l.LineHeight??l.Box!.Value.Bottom-l.Box.Value.Top).Order().ElementAt(g.Count/2);
            // Grow only into the surrounding margin, never into the neighbouring message.
            var pad=Math.Min(.012,medianH*.22);var box=new TextBox(Math.Max(0,b.Left-pad),Math.Max(0,b.Top-pad),Math.Min(1,b.Right+pad),Math.Min(1,b.Bottom+pad));
            if(phoneLike)box=BubbleBounds(frame,box,color);
            var background=Hex(color);var foreground=Ink(frame,b,color);
            var title=phoneLike&&g.Count==1&&Header(g[0]);
            if(plainMenu){double width=Math.Min(.35,Math.Max(.14,box.Right-box.Left));double left=box.Right<.65?Math.Min(1-width,box.Right+.015):Math.Max(0,box.Left-width-.015);box=box with{Left=left,Right=left+width};foreground="#FFFFFF";}
            cells.Add(new(text,"",box,background,foreground,medianH,phoneLike&&!title,title));
            if(clean is not null)Fill(clean,box,color); // Preserve avatars, dividers, badges and the phone's original panel; remove English ink.
        }
        var image=kind==ReadingAreaKind.Notification&&clean is not null?Png(clean):null;
        return new(frame.Width,frame.Height,kind==ReadingAreaKind.Phone?"phone":kind==ReadingAreaKind.Notification?"notification":plainMenu?"menu":kind==ReadingAreaKind.Menu?"settings":"spatial",image,cells);
    }
    // Consecutive bubbles can use the same colour. A stripe of contrasting
    // wallpaper between them is physical separation, not a wrapped line.
    private static bool VisibleGapBetweenBubbles(Frame frame,TextBox upper,TextBox lower)
    {
        var gap=(lower.Top-upper.Bottom)*frame.Height;
        var left=Math.Max(upper.Left,lower.Left);var right=Math.Min(upper.Right,lower.Right);
        if(gap<3||right-left<.025)return false;
        var a=Sample(frame,upper);var b=Sample(frame,lower);
        int different=0,total=0;
        for(int row=1;row<=3;row++)for(int col=1;col<=7;col++){
            var c=Pixel(frame,(int)((left+(right-left)*col/8)*frame.Width),(int)((upper.Bottom+(lower.Top-upper.Bottom)*row/4)*frame.Height));
            if(ColorDistance(c,a)>48&&ColorDistance(c,b)>48)different++;
            total++;
        }
        return different>=total*.75;
    }

    public static PanelLayout ReflowPhone(PanelLayout panel,double? manualFont=null)
    {
        if(panel.Kind!="phone"||panel.Cells.Count==0)return panel;
        double width=panel.Width,originalHeight=panel.Height,cursor=0;
        var heights=panel.Cells.Where(c=>!c.Heading).Select(c=>c.LineHeight*originalHeight).Order().ToArray();
        var bodyFont=manualFont??Math.Max(width*.036,(heights.Length==0?originalHeight*.03:heights[heights.Length/2])*.98);
        var placed=new List<(PanelCell Cell,double Top,double Height)>();
        foreach(var cell in panel.Cells.OrderBy(c=>c.Box.Top)){
            var font=cell.Heading?Math.Max(bodyFont,cell.LineHeight*originalHeight*.98):bodyFont;
            var box=cell.Box;
            var measuredHeight=(box.Bottom-box.Top)*originalHeight;
            var length=Math.Max(cell.Text.Length,cell.Source.Length*.85);
            var widthReserve=Math.Max(length,cell.Source.Length*(box.Right-box.Left<.35?1.8:1.15));
            // Use available horizontal room before growing the whole conversation vertically.
            // Narrow English bubbles must not reserve 1.8x text in the same narrow column.
            if(!cell.Heading){
                var rowsInSource=Math.Max(1,Math.Floor(measuredHeight/(font*1.55)));
                var desired=Math.Max(box.Right-box.Left,Math.Min(.9,(widthReserve/rowsInSource*font*.52+font*.5)/width));
                var blue=cell.Background.Length==7&&int.TryParse(cell.Background.AsSpan(1),System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out var rgb)&&(rgb&255)-((rgb>>16)&255)>45;
                box=blue?box with{Left=Math.Min(box.Left,Math.Max(0,box.Right-desired))}:box with{Right=Math.Max(box.Right,Math.Min(1,box.Left+desired))};
            }
            else{
                var desired=Math.Max(box.Right-box.Left,Math.Min(.9,(widthReserve*font*.52+font*.5)/width));
                var left=Math.Clamp((box.Left+box.Right-desired)/2,0,1-desired);box=box with{Left=left,Right=left+desired};
            }
            var chars=Math.Max(3,(box.Right-box.Left)*width/(font*.52));
            // Reserve the English message's space before translation so incremental results do not resize the page.
            var rows=Math.Max(1,Math.Ceiling(length/chars));
            var height=Math.Max(measuredHeight,rows*font*1.55+font*.45);
            var top=Math.Max(box.Top*originalHeight,cursor);placed.Add((cell with{Box=box},top,height));cursor=top+height+font*.38;
        }
        var total=Math.Max(originalHeight,cursor);
        return panel with{Height=(int)Math.Ceiling(total),Cells=placed.Select(p=>p.Cell with{Box=p.Cell.Box with{Top=p.Top/total,Bottom=(p.Top+p.Height)/total},LineHeight=(p.Cell.Heading?Math.Max(bodyFont,p.Cell.LineHeight*originalHeight*.98):bodyFont)/total}).ToArray()};
    }
    internal static string Ink(Frame frame,TextBox b,byte[] background)
    {
        int light=0,dark=0;var coloured=new Dictionary<int,int>();
        for(int y=(int)(b.Top*frame.Height);y<Math.Min(frame.Height,(int)Math.Ceiling(b.Bottom*frame.Height));y+=2)
        for(int x=(int)(b.Left*frame.Width);x<Math.Min(frame.Width,(int)Math.Ceiling(b.Right*frame.Width));x+=2){var c=Pixel(frame,x,y);if(ColorDistance(c,background)<60)continue;if(c.Max()-c.Min()>60){int key=(c[0]/16<<8)|(c[1]/16<<4)|(c[2]/16);coloured[key]=coloured.GetValueOrDefault(key)+1;}if(c.Sum(v=>(int)v)>570)light++;else if(c.Sum(v=>(int)v)<340)dark++;}
        if(coloured.Count>0&&light==0){var mode=coloured.MaxBy(x=>x.Value);if(mode.Value>=Math.Max(2,dark/2))return Hex([(byte)(((mode.Key>>8)&15)*16+8),(byte)(((mode.Key>>4)&15)*16+8),(byte)((mode.Key&15)*16+8)]);}
        return light>dark?"#FFFFFF":light+dark>0?"#20232A":background.Sum(v=>(int)v)>470?"#20232A":"#FFFFFF";
    }
    // Phone screen search is confined to the selected ROI. Scenery outside it cannot become a phone.
    public static PanelLayout WithImage(Frame frame,PanelLayout panel){
        if(panel.Kind=="phone")return panel with{Image=null};
        var clean=new Frame((byte[])frame.Pixels.Clone(),frame.Width,frame.Height,frame.Stride);
        foreach(var c in panel.Cells.Where(c=>!string.IsNullOrWhiteSpace(c.Text))){var color=c.Background;Fill(clean,c.Box,[(byte)Convert.ToInt32(color[1..3],16),(byte)Convert.ToInt32(color[3..5],16),(byte)Convert.ToInt32(color[5..7],16)]);}
        return panel with{Image=Png(clean)};
    }
    /// <summary>Send measured card colours and cells, never a screenshot of the road around a clipped notification.</summary>
    public static PanelLayout TrimNotification(PanelLayout panel)
    {
        if(panel.Kind!="notification"||panel.Cells.Count==0)return panel;
        var all=panel.Cells.Select(c=>c.Box).Aggregate((a,b)=>a.Union(b));double l=Math.Max(0,all.Left-.015),t=Math.Max(0,all.Top-.015),r=Math.Min(1,all.Right+.015),b=Math.Min(1,all.Bottom+.015);
        var w=Math.Max(1,(int)Math.Ceiling((r-l)*panel.Width));var h=Math.Max(1,(int)Math.Ceiling((b-t)*panel.Height));
        return panel with{Image=null,Width=w,Height=h,Cells=panel.Cells.Select(c=>c with{Box=new((c.Box.Left-l)/(r-l),(c.Box.Top-t)/(b-t),(c.Box.Right-l)/(r-l),(c.Box.Bottom-t)/(b-t)),LineHeight=c.LineHeight*panel.Height/h}).ToArray()};
    }
    public static CropRegion? FindPhone(Frame frame)=>FindPanel(frame,true,175)??FindPanel(frame,true,145)??FindPanel(frame,true,115);
    public static CropRegion? FindMessage(Frame frame)=>FindPanel(frame,false,155)??FindPanel(frame,false,125);
    // Only a pixel candidate. A clipped/tall card must additionally pass sender,
    // message surface and dialogue ownership checks before it may be displayed.
    public static CropRegion? FindCompactMessage(Frame frame)=>FindPanel(frame,false,155,compactMessage:true)??FindPanel(frame,false,125,compactMessage:true);
    public static CropRegion? FindExtendedMessage(Frame frame)=>FindPanel(frame,false,155,true)??FindPanel(frame,false,125,true);
    private static CropRegion? FindPanel(Frame frame,bool phone,int threshold,bool extendedMessage=false,bool compactMessage=false)
    {
        if(frame.Width<90||frame.Height<(phone?150:60))return null;
        const int step=6;int w=frame.Width/step,h=frame.Height/step;var light=new bool[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int votes=0;foreach(var (dx,dy) in new[]{(1,1),(4,1),(1,4),(4,4),(2,2)}){int i=(y*step+dy)*frame.Stride+(x*step+dx)*4;int red=frame.Pixels[i+2],green=frame.Pixels[i+1],blue=frame.Pixels[i];int lo=Math.Min(red,Math.Min(green,blue)),hi=Math.Max(red,Math.Max(green,blue));if(lo>=threshold&&hi-lo<=45||compactMessage&&blue>150&&green>75&&blue-red>45)votes++;}light[y*w+x]=votes>=3;
        }
        var components=new List<(int L,int T,int R,int B,int Count)>();
        var seen=new bool[light.Length];(int L,int T,int R,int B,int Count)? best=null;
        for(int start=0;start<light.Length;start++){
            if(!light[start]||seen[start])continue;var stack=new Stack<int>();stack.Push(start);seen[start]=true;
            int l=w,t=h,r=0,b=0,n=0;
            while(stack.TryPop(out var i)){int x=i%w,y=i/w;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);n++;
                void Add(int at){if(!seen[at]&&light[at]){seen[at]=true;stack.Push(at);}}
                if(x>0)Add(i-1);if(x+1<w)Add(i+1);if(y>0)Add(i-w);if(y+1<h)Add(i+w);
            }
            components.Add((l,t,r,b,n));
            var pw=(r-l+1)*step;var ph=(b-t+1)*step;
            // A notification is a compact, bounded card, not the light road reaching the ROI edge.
            if(!phone&&(extendedMessage
                ?ph>pw*1.15||n<(r-l+1)*(b-t+1)*.82
                :pw>frame.Width*.95||ph>frame.Height*.65||pw<ph*1.5||n<(r-l+1)*(b-t+1)*.82))continue;
            if(phone?(pw<frame.Width*.14||ph<frame.Height*.38||ph<pw*1.1||ph>pw*4.5||n<((r-l+1)*(b-t+1))*.38):(pw<(compactMessage?Math.Max(72,frame.Width*.12):frame.Width*.4)||ph<(compactMessage?Math.Max(24,frame.Height*.06):frame.Height*.14)||ph>pw*(extendedMessage?1.15:.85)||n<((r-l+1)*(b-t+1))*.65))continue;
            if(best is null||n>best.Value.Count)best=(l,t,r,b,n);
        }
        if(phone){
            foreach(var c in components){int cw=c.R-c.L+1;if(cw*step<frame.Height*.12||cw*step>frame.Height*.65||c.Count<cw*3)continue;
                int l=c.L,r=c.R,t=c.T,b=c.B,n=c.Count;
                foreach(var part in components.Where(p=>p!=c).OrderByDescending(p=>p.Count)){
                    int overlap=Math.Min(r,part.R)-Math.Max(l,part.L)+1;
                    if(overlap<cw*.8||part.R-part.L+1>cw*1.2||part.B<t-cw||part.T>b+cw)continue;
                    l=Math.Min(l,part.L);r=Math.Max(r,part.R);t=Math.Min(t,part.T);b=Math.Max(b,part.B);n+=part.Count;
                }
                int pw=(r-l+1)*step,ph=(b-t+1)*step;
                if(ph<frame.Height*.32||ph<pw*1.1||ph>pw*4.5||n<(r-l+1)*(b-t+1)*.38)continue;
                if(best is null||n>best.Value.Count)best=(l,t,r,b,n);
            }
        }
        return best is {} a?new((double)a.T*step/frame.Height,(double)(a.B+1)*step/frame.Height,(double)a.L*step/frame.Width,(double)(a.R+1)*step/frame.Width):null;
    }
    // Recover the padding around each message instead of using only the OCR ink box.
    private static TextBox BubbleBounds(Frame frame,TextBox text,byte[] color)
    {
        int l=(int)(text.Left*frame.Width),r=Math.Min(frame.Width-1,(int)(text.Right*frame.Width)),t=(int)(text.Top*frame.Height),b=Math.Min(frame.Height-1,(int)(text.Bottom*frame.Height));
        int maxX=Math.Max(4,(int)(frame.Width*.12)),maxY=Math.Max(3,(int)((b-t)*.45));
        bool Column(int x){int ok=0,total=0;for(int y=t;y<=b;y+=Math.Max(1,(b-t)/12)){total++;if(ColorDistance(Pixel(frame,x,y),color)<24)ok++;}return ok>=total*.85;}
        bool Row(int y){int ok=0,total=0;for(int x=l;x<=r;x+=Math.Max(1,(r-l)/16)){total++;if(ColorDistance(Pixel(frame,x,y),color)<24)ok++;}return ok>=total*.9;}
        int origin=l;while(l>0&&origin-l<maxX&&Column(l-1))l--;origin=r;while(r+1<frame.Width&&r-origin<maxX&&Column(r+1))r++;
        origin=t;while(t>0&&origin-t<maxY&&Row(t-1))t--;origin=b;while(b+1<frame.Height&&b-origin<maxY&&Row(b+1))b++;
        return new((double)l/frame.Width,(double)t/frame.Height,(double)(r+1)/frame.Width,(double)(b+1)/frame.Height);
    }
    public static bool PhoneSurfacePresent(Frame f,CropRegion region){int light=0,total=0;for(int row=0;row<12;row++)for(int col=0;col<8;col++){var c=Pixel(f,(int)((region.Left+(region.Right-region.Left)*(col+.5)/8)*f.Width),(int)((region.Top+(region.Bottom-region.Top)*(row+.5)/12)*f.Height));if(c.Max()-c.Min()<75&&c.Sum(x=>(int)x)>300)light++;total++;}return light>=total/5;}
    public static bool HasDarkBackground(Frame f,TextBox box)=>Sample(f,box).Max()<110;
    public static bool HasMessageSurface(Frame frame,TextBox box){var c=Sample(frame,box);return c.Min()>125&&c.Max()-c.Min()<65||c[2]>150&&c[1]>75&&c[2]-c[0]>45;}
    internal static byte[] Pixel(Frame f,int x,int y){var i=Math.Clamp(y,0,f.Height-1)*f.Stride+Math.Clamp(x,0,f.Width-1)*4;return [f.Pixels[i+2],f.Pixels[i+1],f.Pixels[i]];}
    internal static byte[] Sample(Frame f,TextBox b)
    {
        // Modal quantized colour ignores the thin glyphs; stable on both dark menus and white/blue bubbles.
        var colors=new Dictionary<int,int>();
        for(double y=b.Top;y<b.Bottom;y+=Math.Max(.003,(b.Bottom-b.Top)/12))for(double x=b.Left;x<b.Right;x+=Math.Max(.003,(b.Right-b.Left)/16)){
            var c=Pixel(f,(int)(x*f.Width),(int)(y*f.Height));var key=((c[0]/16)<<8)|((c[1]/16)<<4)|(c[2]/16);colors[key]=colors.GetValueOrDefault(key)+1;
        }
        var mode=colors.Count==0?0:colors.MaxBy(k=>k.Value).Key;return [(byte)(((mode>>8)&15)*16+8),(byte)(((mode>>4)&15)*16+8),(byte)((mode&15)*16+8)];
    }
    private static int ColorDistance(byte[] a,byte[] b)=>a.Zip(b,(x,y)=>Math.Abs(x-y)).Max();
    private static string Hex(byte[] c)=>$"#{c[0]:X2}{c[1]:X2}{c[2]:X2}";
    internal static void Fill(Frame f,TextBox b,byte[] c){for(int y=(int)(b.Top*f.Height);y<Math.Min(f.Height,(int)Math.Ceiling(b.Bottom*f.Height));y++)for(int x=(int)(b.Left*f.Width);x<Math.Min(f.Width,(int)Math.Ceiling(b.Right*f.Width));x++){int i=y*f.Stride+x*4;f.Pixels[i]=c[2];f.Pixels[i+1]=c[1];f.Pixels[i+2]=c[0];f.Pixels[i+3]=255;}}
    /// <summary>Bounded lossless local preview; no screenshot is uploaded to a translation provider.</summary>
    internal static string Png(Frame frame,bool alpha=false,int maxWidth=360,int maxHeight=760)
    {
        var ratio=Math.Min(1,Math.Min((double)maxWidth/frame.Width,(double)maxHeight/frame.Height));int w=Math.Max(1,(int)(frame.Width*ratio)),h=Math.Max(1,(int)(frame.Height*ratio));
        using var output=new MemoryStream();output.Write(new byte[]{137,80,78,71,13,10,26,10});
        void Chunk(string name,byte[] data){var type=System.Text.Encoding.ASCII.GetBytes(name);Span<byte> n=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(n,data.Length);output.Write(n);output.Write(type);output.Write(data);uint crc=0xffffffff;foreach(var v in type.Concat(data)){crc^=v;for(int k=0;k<8;k++)crc=(crc&1)!=0?0xedb88320^(crc>>1):crc>>1;}BinaryPrimitives.WriteUInt32BigEndian(n,crc^0xffffffff);output.Write(n);}
        var header=new byte[13];BinaryPrimitives.WriteInt32BigEndian(header,w);BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h);header[8]=8;header[9]=(byte)(alpha?6:2);Chunk("IHDR",header);
        using var packed=new MemoryStream();using(var zip=new ZLibStream(packed,CompressionLevel.Fastest,true)){
            int channels=alpha?4:3;var row=new byte[1+w*channels];for(int y=0;y<h;y++){int offset=(int)(y/ratio)*frame.Stride;for(int x=0;x<w;x++){int i=offset+(int)(x/ratio)*4;row[1+x*channels]=frame.Pixels[i+2];row[2+x*channels]=frame.Pixels[i+1];row[3+x*channels]=frame.Pixels[i];if(alpha)row[4+x*channels]=frame.Pixels[i+3];}zip.Write(row);}
        }
        Chunk("IDAT",packed.ToArray());Chunk("IEND",[]);return Convert.ToBase64String(output.ToArray());
    }
}
