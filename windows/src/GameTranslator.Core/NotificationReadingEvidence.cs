// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

public static class NotificationReadingEvidence
{
    private static readonly Regex ControlWords=new(@"\b(?:SELECT|SELEC|BACK|BICK|EXIT|CLOSE MENU|ADD MARKER|SET DESTINATION|TURN OFF|SCROLL|SEND|GREET|TAUNT|DEFUSE|PROVOKE)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    private static readonly Regex ButtonToken=new(@"(?:^|\s)(?:[O0XABY]|LB|RB|LT|RT)(?:\s|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    private static bool ShortReply(string text)=>Regex.IsMatch(text.Trim(),@"^(?:Hi|Hey|Hello|OK|Okay|Yes|No|Sure|Fine|Sorry|Agreed|Maybe|Wait|Done|Thanks)[.!?]?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static bool IsBody(string source)
    {
        var text=source.Trim();
        if(text.Length==0)return false;
        if(IsSystemNotice(text))return true;
        var clean=Regex.Replace(text,@"^[^\p{L}]+","").Trim();
        if(ArabicGameNames.Speaker(clean) is not null)return false;
        if(AuxiliaryReadingEvidence.IsControl(text)||ControlPrompts.Ready(text) is not null)return false;
        // The recorded OCR "iTUDlO O SELECT O BACK O" is controller chrome,
        // even when a bright scene patch looks like a rectangular card.
        if(ControlWords.Matches(text).Count>=2&&ButtonToken.IsMatch(text))return false;
        if(ShortReply(clean))return true;
        return clean.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=2&&
            (!Regex.IsMatch(clean,@"^[A-Z][a-z]+(?: [A-Z][a-z]+){0,2}$")||clean.IndexOfAny(['!','?','.'])>=0);
    }

    internal static bool HasBody(Reading reading)=>reading.Lines.Any(l=>l.Box is not null&&IsBody(l.Text));

    public static bool Accepts(Frame crop,Reading reading,Func<string,TextBox,bool>? isDialogue=null,bool boundedCard=false)
    {
        if(PhoneReadingEvidence.Incompatible(reading,true)||!HasBody(reading))return false;
        var rows=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=2).OrderBy(l=>l.Box!.Value.Top).ToArray();
        if(rows.Length==0||rows.Length>(boundedCard?32:16)||rows.Any(l=>(isDialogue?.Invoke(l.Text,l.Box!.Value)??false)))return false;
        var title=rows[0].Text.Trim();
        bool Bright(TextLine line)=>SpatialText.HasMessageSurface(crop,line.Box!.Value);
        bool Dark(TextLine line)=>boundedCard&&SpatialText.HasDarkBackground(crop,line.Box!.Value)&&VisibleInk(crop,line.Box.Value);
        if(rows.Length==1&&IsSystemNotice(title)&&(Bright(rows[0])||Dark(rows[0])))return true;
        bool author=!title.Contains(':')&&title.Length<=45&&(ArabicGameNames.Speaker(title) is not null||Regex.IsMatch(title,@"^[A-Z][a-z]+(?: [A-Z][a-z]+){0,2}$"));
        bool headerBadge=boundedCard&&rows.Length>1&&rows[0].Box!.Value.Top<.3&&title.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<=3&&!PhoneReadingEvidence.IsDialogue(title);
        bool knownAuthor=ArabicGameNames.Speaker(title) is not null;
        if(rows.Skip(1).Any()&&knownAuthor&&rows[0].Box!.Value.Top<.48&&Dark(rows[0])&&rows.Skip(1).All(Dark)
            &&rows.Skip(1).Any(l=>!PhoneReadingEvidence.IsDialogue(l.Text)&&!AuxiliaryReadingEvidence.IsControl(l.Text)))return true;
        if(rows.Where((line,index)=>!(index==0&&headerBadge)).Any(l=>!Bright(l)))return false;
        // A short reply such as "OK" is real content when the known
        // sender and the reply are independently measured on the card.
        if(knownAuthor&&rows.Length==2&&rows[0].Box!.Value.Top<.30&&
            rows[1].Box!.Value.Top>rows[0].Box!.Value.Bottom&&ShortReply(rows[1].Text)&&Bright(rows[1]))return true;
        if(rows.Length>1&&author&&!Regex.IsMatch(title,@"^(?:Hey|Hi|Hello|Okay|OK|Yes|No|Wait|Done|Thanks|Sorry|New messages?)$",RegexOptions.IgnoreCase)
            &&rows.Skip(1).Any(l=>l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3))return true;
        // Missing sender OCR must not hide a measured incoming card's readable
        // body. This fallback is available only after card geometry was verified;
        // it cannot turn arbitrary gameplay or a two-speaker subtitle into a notice.
        if(!boundedCard||rows.Any(l=>PhoneReadingEvidence.IsDialogue(l.Text)||AuxiliaryReadingEvidence.IsControl(l.Text)||ControlPrompts.Ready(l.Text) is not null))return false;
        return rows.Any(l=>IsBody(l.Text)&&(Bright(l)||Dark(l))&&l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3&&l.Text.Any(char.IsLower)&&VisibleInk(crop,l.Box!.Value));
    }
    internal static bool IsSystemNotice(string text)=>Ready(text) is not null;

    internal static string? Ready(string text)=>text.Trim().TrimEnd('.', '!').ToUpperInvariant() switch
    {
        "MAP UPDATED"=>"تم تحديث الخريطة",
        "MISSION PASSED"=>"اكتملت المهمة",
        "TRANSACTION COMPLETE"=>"اكتملت المعاملة",
        "NEW MESSAGE"=>"رسالة جديدة",
        "NEW CONTACT"=>"جهة اتصال جديدة",
        "SAVE COMPLETE" or "SAVED"=>"تم الحفظ",
        "SAVING"=>"جارٍ الحفظ",
        "PAUSED"=>"إيقاف مؤقت",
        _=>null
    };

    internal static bool MayContainDarkNotice(Frame crop)
    {
        int hits=0;
        for(int y=1;y<crop.Height-1;y+=2)
        for(int x=1;x<crop.Width-1;x+=2)
        {
            int n=y*crop.Stride+x*4;
            if(crop.Pixels[n+1]<150||crop.Pixels[n]<125||crop.Pixels[n+2]<125)continue;
            if(Math.Min(crop.Pixels[n-4+1],crop.Pixels[n+crop.Stride+1])<95&&++hits>=4)return true;
        }
        return false;
    }

    private static bool VisibleInk(Frame frame,TextBox box){var color=SpatialText.Sample(frame,box);int hits=0;for(int y=Math.Max(0,(int)(box.Top*frame.Height));y<Math.Min(frame.Height,box.Bottom*frame.Height);y+=2)for(int x=Math.Max(0,(int)(box.Left*frame.Width));x<Math.Min(frame.Width,box.Right*frame.Width);x+=2){int n=y*frame.Stride+x*4;if(Math.Max(Math.Abs(frame.Pixels[n+2]-color[0]),Math.Max(Math.Abs(frame.Pixels[n+1]-color[1]),Math.Abs(frame.Pixels[n]-color[2])))>50&&++hits>=4)return true;}return false;}
}
