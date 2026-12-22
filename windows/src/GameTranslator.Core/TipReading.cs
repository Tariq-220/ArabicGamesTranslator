// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

internal static class TipReading
{
    internal static string? Ready(string text) => TextMatch.Normalize(text)==
        "missing will impact your score use combat focus to highlight targets and line up your shot"
        ? "سيؤثر إخفاقك في إصابة الهدف على نتيجتك. استخدم التركيز القتالي لإبراز الأهداف وتسديد طلقاتك." : null;

    public static Reading Select(Frame crop, Reading reading)
    {
        var lines=reading.Lines.Where(line=>line.Box is {} box&&line.Text.Any(char.IsLetter)&&
            SpatialText.Sample(crop,box).Max()<140&&!PhoneReadingEvidence.IsDialogue(line.Text)&&ControlPrompts.Ready(line.Text) is null)
            .OrderBy(line=>line.Box!.Value.Top).Take(24).ToArray();
        for(int i=0;i<lines.Length;i++){
            var anchor=lines[i];var first=anchor.Box!.Value;var bounds=first;var previous=first;
            var parts=new List<string>{anchor.Text.Trim()};
            var background=SpatialText.Sample(crop,first);
            foreach(var line in lines.Skip(i+1)){
                var next=line.Box!.Value;
                if(next.Top-previous.Bottom>Math.Max(previous.Bottom-previous.Top,next.Bottom-next.Top)*1.15)break;
                if(next.Top<=previous.Top||Math.Abs(first.Left-next.Left)>.085||
                   SpatialText.Sample(crop,next).Zip(background,(a,b)=>Math.Abs(a-b)).Max()>=38)continue;
                parts.Add(line.Text.Trim());bounds=bounds.Union(next);previous=next;
                if(parts.Count==5)break;
            }
            var text=string.Join(" ",parts);
            if((parts.Count>=2&&text.Length>=26||Ready(text) is not null)&&text.Length<=300&&bounds.Right-bounds.Left>.15&&bounds.Bottom-bounds.Top<.64)
                return new Reading([new(text,bounds,LineHeight:first.Bottom-first.Top)]);
        }
        return Reading.Empty;
    }

    internal static (PanelLayout Panel,CropRegion Output)? PlaceNotice(PanelLayout panel,TextBox roi,int width,int height,int fontSize,bool match,bool below=false)
    {
        var cells=panel.Cells.Where(cell=>!string.IsNullOrWhiteSpace(cell.Text)).OrderBy(cell=>cell.Box.Top).ToArray();
        if(cells.Length==0)return null;
        var source=panel.Cells.Select(cell=>cell.Box).Aggregate((first,next)=>first.Union(next)).PlacedIn(roi);
        double w=Math.Min(.32,source.Right-source.Left+.016),right=Math.Min(.996,source.Right+.006);
        double left=Math.Max(.004,right-w),total=.006;
        var metrics=new List<(double Font,double Height)>();
        foreach(var cell in cells){
            double glyph=Math.Clamp(cell.LineHeight*(roi.Bottom-roi.Top),.008,.020);
            if(!match)glyph=Math.Min(glyph*1.25,fontSize/1080d);
            double lines=Math.Max(1,Math.Ceiling(cell.Text.Length*glyph*.54*height/(Math.Max(.01,w-.016)*width)));
            double row=glyph*(lines*1.30+.38);
            metrics.Add((glyph,row));total+=row;
        }
        // Keep a compact card for short messages, but reserve actual Arabic
        // line height when a longer message wraps instead of crushing it.
        double fitted=Math.Min(.16,Math.Min(total,Math.Max(.08,source.Bottom-source.Top+.028)));
        double aboveTop=source.Top-.008-fitted,belowTop=source.Bottom+.008;
        double top=below?belowTop:aboveTop;
        if(top<0||top+fitted>1)top=below?aboveTop:belowTop;
        if(top<0||top+fitted>1)return null;
        double y=.003;
        var result=new List<PanelCell>();
        var body=cells.Where(c=>!c.Heading).ToArray();
        if(body.Length==0)body=cells;
        var surface=body.OrderByDescending(c=>body.Count(b=>ColorDistance(c.Background,b.Background)<=32)).First().Background;
        for(int i=0;i<cells.Length;i++){
            var (glyph,row)=metrics[i];double end=y+row;
            result.Add(cells[i] with{Box=new(.032,.035+.93*(i==0?0:y/total),.968,.035+.93*(i+1==cells.Length?1:end/total)),
                Bubble=false,LineHeight=glyph/total*(cells[i].Heading ? .92 : 1),
                Background=surface,
                Foreground=!cells[i].Heading&&ColorDistance(cells[i].Background,surface)>32?Contrast(surface):cells[i].Foreground});
            y=end;
        }
        int pw=Math.Max(1,(int)((right-left)*width)),ph=Math.Max(1,(int)(fitted*height));
        return (new(pw,ph,"notification",NoticePlate(pw,ph,surface),result),
            new(top,top+fitted,left,right));
    }

    private static int ColorDistance(string a,string b){
        if(!CaptionAppearance.IsColor(a)||!CaptionAppearance.IsColor(b))return 255;
        int x=Convert.ToInt32(a[1..],16),y=Convert.ToInt32(b[1..],16);
        return Math.Max(Math.Abs((x>>16)-(y>>16)),Math.Max(Math.Abs(((x>>8)&255)-((y>>8)&255)),Math.Abs((x&255)-(y&255))));
    }
    private static string Contrast(string color){
        if(!CaptionAppearance.IsColor(color))return "#20232A";
        int v=Convert.ToInt32(color[1..],16);
        return ((v>>16)*.299+((v>>8)&255)*.587+(v&255)*.114)>154?"#20232A":"#FFFFFF";
    }

    private static string NoticePlate(int width,int height,string sampled)
    {
        double scale=Math.Min(1,Math.Min(512d/width,180d/height));
        int w=Math.Max(1,(int)Math.Round(width*scale)),h=Math.Max(1,(int)Math.Round(height*scale));
        if(!CaptionAppearance.IsColor(sampled)||!int.TryParse(sampled.AsSpan(1),System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture,out int rgb))rgb=0xD6EEF1;
        var plate=Frame.Blank(w,h);
        double radius=Math.Min(w,h)*.18;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            double dx=Math.Max(0,radius-Math.Min(x+.5,w-x-.5)),dy=Math.Max(0,radius-Math.Min(y+.5,h-y-.5));
            int i=y*plate.Stride+x*4;
            plate.Pixels[i]=(byte)rgb;plate.Pixels[i+1]=(byte)(rgb>>8);plate.Pixels[i+2]=(byte)(rgb>>16);
            plate.Pixels[i+3]=(byte)Math.Clamp((radius+.5-Math.Sqrt(dx*dx+dy*dy))*255,0,255);
        }
        return SpatialText.Png(plate,true,512,180);
    }

    internal static (PanelLayout Panel,CropRegion Output)? Arrange(Frame crop,TextLine line,TextBox roi,string text,int width,int height,bool above)
    {
        if(line.Box is not {} box)return null;
        var original=box.PlacedIn(roi);
        double glyph=Math.Clamp((line.LineHeight??box.Bottom-box.Top)*(roi.Bottom-roi.Top),.007,.018);
        double left=Math.Max(.004,original.Left-.004),right=Math.Min(.99,original.Right+.004);
        double h=Math.Min(.105,original.Bottom-original.Top+glyph*.55);
        double before=original.Top-.006-h,after=original.Bottom+.006;
        double top=above?before:after;
        if(top<0||top+h>1)top=above?after:before;
        if(top<0||top+h>1)return null;
        var rgb=SpatialText.Sample(crop,box);
        var light=rgb[0]*.299+rgb[1]*.587+rgb[2]*.114;
        double shade=light>44?44/light:1;
        string background=$"#{(int)(rgb[0]*shade):X2}{(int)(rgb[1]*shade):X2}{(int)(rgb[2]*shade):X2}";
        return (new(Math.Max(1,(int)((right-left)*width)),Math.Max(1,(int)(h*height)),"map",null,
            [new(line.Text,text,new(0,0,1,1),background,"#FFFFFF",glyph/h)]),new(top,top+h,left,right));
    }
}
