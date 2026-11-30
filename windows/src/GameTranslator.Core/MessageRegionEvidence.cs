// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Recover a message inside an expanded user ROI from spatial OCR, without another OCR pass.</summary>
public static class MessageRegionEvidence
{
    public static CropRegion? Phone(Frame frame,Reading reading,TextBox selected)
    {
        if(PhoneReadingEvidence.Incompatible(reading,true))return null;
        var lines=reading.Lines.Where(l=>l.Box is not null).OrderBy(l=>l.Box!.Value.Top).ToArray();
        foreach(var header in lines.Take(6).Where(l=>!l.Text.Contains(':')&&ArabicGameNames.Speaker(l.Text.Trim()) is not null))
        {
            var h=header.Box!.Value;var center=(h.Left+h.Right)/2;
            var radius=Math.Clamp((h.Bottom-h.Top)*frame.Height/frame.Width*11,.16,.43);
            var body=lines.Where(l=>l!=header&&l.Box!.Value.Top>h.Bottom&&Math.Abs((l.Box.Value.Left+l.Box.Value.Right)/2-center)<radius
                &&!PhoneReadingEvidence.IsDialogue(l.Text)&&PhonePanelTracker.Body(new(l.Text,"",l.Box.Value,"#FFFFFF","#20232A",.03))).ToArray();
            if(body.Length<3)continue;
            var region=Bounds(new Reading(new[]{header}.Concat(body)),.025);
            if(region is null||(region.Bottom-region.Top)*frame.Height<(region.Right-region.Left)*frame.Width*1.05)continue;
            var crop=RegionCropper.Crop(frame,region);var focused=Project(new Reading(new[]{header}.Concat(body)),region);
            var absolute=new TextBox(region.Left,region.Top,region.Right,region.Bottom).PlacedIn(selected);
            if(PhoneReadingEvidence.VerifiedConversation(crop,focused,new(absolute.Top,absolute.Bottom,absolute.Left,absolute.Right)))return region;
        }
        return null;
    }
    public static CropRegion? Notification(Frame frame,Reading reading,CropRegion selected,Func<string,TextBox,bool>? dialogue=null)
    {
        // A tight manually selected card may touch every ROI edge. Pixel connected
        // components alone cannot distinguish that from a road; require text too.
        if((selected.Right-selected.Left)*(selected.Bottom-selected.Top)>.20||selected.Bottom-selected.Top>.42
            ||PhoneReadingEvidence.Incompatible(reading,true))return null;
        var rows=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=2).OrderBy(l=>l.Box!.Value.Top).ToArray();
        if(rows.Length==0||rows.Length>12||rows.Any(l=>dialogue?.Invoke(l.Text,l.Box!.Value)??false))return null;
        if(rows.Any(l=>!SpatialText.HasMessageSurface(frame,l.Box!.Value)))return null;
        var header=rows[0];var title=header.Text.Trim();
        var author=rows.Length>1&&!title.Contains(':')&&title.Length<=45
            &&(ArabicGameNames.Speaker(title) is not null||Regex.IsMatch(title,@"^[A-Z][a-z]+(?: [A-Z][a-z]+){0,2}$"));
        var status=rows.Length==1&&Regex.IsMatch(title,@"^(?:Map updated|Mission passed|Transaction complete)[.!]?$",RegexOptions.IgnoreCase);
        if(!status&&(!author||!rows.Skip(1).Any(l=>l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3)))return null;
        var bounds=Bounds(new Reading(rows),.025);
        if(bounds is null||(bounds.Right-bounds.Left)*frame.Width<(bounds.Bottom-bounds.Top)*frame.Height*1.15)return null;
        return bounds;
    }
    private static CropRegion? Bounds(Reading reading,double pad)
    {
        if(reading.Box is not {} b)return null;
        return new(Math.Max(0,b.Top-pad),Math.Min(1,b.Bottom+pad),Math.Max(0,b.Left-pad),Math.Min(1,b.Right+pad));
    }
    public static Reading Project(Reading reading,CropRegion region)
    {
        double w=region.Right-region.Left,h=region.Bottom-region.Top;
        return new(reading.Lines.Where(l=>l.Box is {} b&&(b.Left+b.Right)/2>=region.Left&&(b.Left+b.Right)/2<=region.Right
            &&(b.Top+b.Bottom)/2>=region.Top&&(b.Top+b.Bottom)/2<=region.Bottom).Select(l=>l with{
                Box=new(Math.Clamp((l.Box!.Value.Left-region.Left)/w,0,1),Math.Clamp((l.Box.Value.Top-region.Top)/h,0,1),
                    Math.Clamp((l.Box.Value.Right-region.Left)/w,0,1),Math.Clamp((l.Box.Value.Bottom-region.Top)/h,0,1)),
                LineHeight=l.LineHeight is {} height?height/h:null
            }));
    }
}
