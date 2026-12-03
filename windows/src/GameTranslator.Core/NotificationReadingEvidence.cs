// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

public static class NotificationReadingEvidence
{
    public static bool Accepts(Frame crop,Reading reading,Func<string,TextBox,bool>? isDialogue=null,bool boundedCard=false)
    {
        if(PhoneReadingEvidence.Incompatible(reading,true))return false;
        var rows=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=2).OrderBy(l=>l.Box!.Value.Top).ToArray();
        if(rows.Length==0||rows.Length>(boundedCard?32:16)||rows.Any(l=>(isDialogue?.Invoke(l.Text,l.Box!.Value)??false)))return false;
        var title=rows[0].Text.Trim();
        if(rows.Length==1&&SpatialText.HasMessageSurface(crop,rows[0].Box!.Value)&&Regex.IsMatch(title,@"^(?:Map updated|Mission passed|Transaction complete)[.!]?$",RegexOptions.IgnoreCase))return true;
        bool author=!title.Contains(':')&&title.Length<=45&&(ArabicGameNames.Speaker(title) is not null||Regex.IsMatch(title,@"^[A-Z][a-z]+(?: [A-Z][a-z]+){0,2}$"));
        bool headerBadge=boundedCard&&rows.Length>1&&rows[0].Box!.Value.Top<.3&&title.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<=3&&!PhoneReadingEvidence.IsDialogue(title);
        if(rows.Where((line,index)=>!(index==0&&headerBadge)).Any(l=>!SpatialText.HasMessageSurface(crop,l.Box!.Value)))return false;
        if(rows.Length>1&&author&&!Regex.IsMatch(title,@"^(?:Hey|Hi|Hello|Okay|OK|Yes|No|Wait|Done|Thanks|Sorry|New messages?)$",RegexOptions.IgnoreCase)
            &&rows.Skip(1).Any(l=>l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3))return true;
        // Missing sender OCR must not hide a measured incoming card's readable
        // body. This fallback is available only after card geometry was verified;
        // it cannot turn arbitrary gameplay or a two-speaker subtitle into a notice.
        if(!boundedCard||rows.Any(l=>PhoneReadingEvidence.IsDialogue(l.Text)||AuxiliaryReadingEvidence.IsControl(l.Text)||ControlPrompts.Ready(l.Text) is not null))return false;
        return rows.Any(l=>SpatialText.HasMessageSurface(crop,l.Box!.Value)&&l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3&&l.Text.Any(char.IsLower)&&VisibleInk(crop,l.Box!.Value));
    }
    private static bool VisibleInk(Frame frame,TextBox box){var color=SpatialText.Sample(frame,box);int hits=0;for(int y=Math.Max(0,(int)(box.Top*frame.Height));y<Math.Min(frame.Height,box.Bottom*frame.Height);y+=2)for(int x=Math.Max(0,(int)(box.Left*frame.Width));x<Math.Min(frame.Width,box.Right*frame.Width);x+=2){int n=y*frame.Stride+x*4;if(Math.Max(Math.Abs(frame.Pixels[n+2]-color[0]),Math.Max(Math.Abs(frame.Pixels[n+1]-color[1]),Math.Abs(frame.Pixels[n]-color[2])))>50&&++hits>=4)return true;}return false;}
}
