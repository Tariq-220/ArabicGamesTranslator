// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Manual geometry selects where to read, not permission to treat gameplay as a phone.</summary>
public static class PhoneReadingEvidence
{
    public static bool IsDialogue(string text){var(name,_)=CaptionAppearance.SplitSpeaker(text);return name.Length>0&&ArabicGameNames.Speaker(name.TrimEnd(':','：')) is not null;}
    private static bool Distance(string text)=>Regex.IsMatch(text.Trim(),@"^[+\s\d.,]+\s*(?:m|km|mi|ft|me)\s*$",RegexOptions.IgnoreCase);
    public static Reading WithoutGameplay(Reading reading,Frame? verifiedPhone=null)
    {
        var kept=new List<TextLine>();TextBox? previous=null;
        foreach(var line in reading.Lines){
            if(IsDialogue(line.Text)&&!(verifiedPhone is not null&&AuthorOnPhone(verifiedPhone,reading,line))){previous=line.Box;continue;}
            if(Distance(line.Text))continue;
            if(previous is {} p&&line.Box is {} b){var h=Math.Max(p.Bottom-p.Top,b.Bottom-b.Top);if(b.Top>=p.Top&&b.Top-p.Bottom<h*1.4&&Math.Min(p.Right,b.Right)>Math.Max(p.Left,b.Left)){previous=b;continue;}}
            previous=null;kept.Add(line);
        }
        return new Reading(kept);
    }
    private static bool AuthorOnPhone(Frame frame,Reading reading,TextLine author)
    {
        // The caller verified the page; group-chat authors may sit on dark wallpaper.
        if(author.Box is not {} b)return false;
        return reading.Lines.Any(other=>other!=author&&other.Box is {} n&&n.Top>=.16&&other.Text.Count(char.IsLetter)>=3
            &&Math.Min(b.Right,n.Right)>Math.Max(b.Left,n.Left)
            &&Math.Max(0,Math.Max(b.Top-n.Bottom,n.Top-b.Bottom))<=Math.Max(.14,Math.Max(b.Bottom-b.Top,n.Bottom-n.Top)*1.8));
    }
    public static bool Incompatible(Reading reading,bool verifiedPhoneAuthors=false)
    {
        var text=reading.Text;
        if(Regex.IsMatch(text,@"\bMAP\b[\s\S]{0,100}\b(?:BRIEF|PROGRESS)\b|\bBRIEF\b[\s\S]{0,80}\bPROGRESS\b|\bPROGRESS\b[\s\S]{0,80}\bBRIEF\b",RegexOptions.IgnoreCase))return true;
        var mapNavigation=reading.Lines.Count(l=>Regex.IsMatch(l.Text.Trim(),@"^(STORY|OPTIONAL|JASON ONLY|LUCIA ONLY|VCIA TAKEDOWN)$",RegexOptions.IgnoreCase));
        if(mapNavigation>=2)return true;
        if(reading.Lines.Any(l=>Regex.IsMatch(l.Text.Trim(),@"^[JL]?\s*(Jason|Lucia) only$",RegexOptions.IgnoreCase))&&reading.Lines.Any(l=>l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=5))return true;
        // Store/bank map panels are often inside a phone ROI while their MAP header is outside it.
        // Require two distinct whole UI fields, never prose merely mentioning a shop or destination.
        var fields=reading.Lines.Select(l=>Regex.Match(l.Text.Trim(),@"^(SELL VALUE|REGISTRATION FEE|PARKING SPOTS|TAKE VALUE|KEY VALUABLES|CASH DRAWER|VAULT|FEATURES|SECURITY|STYLE)(?:\s*(?:HIGH|MEDIUM|LOW|[\d?$£€,.()\-–]+))?$",RegexOptions.IgnoreCase)).Where(m=>m.Success).Select(m=>m.Groups[1].Value.ToUpperInvariant()).Distinct().Count();
        if(fields>=2)return true;
        // Recorded weapon/vehicle wheels on pale scenery are not message bubbles.
        var inventory=reading.Lines.Select(l=>l.Text.Trim()).Where(t=>Regex.IsMatch(t,@"^(?:ITEMS|WEAPONS|UNARMED|IN HAND|DAMAGE|ACCUR[A-Z]*|ACCURI|HANDL[A-Z]*|RANGE|SPEED|ACCEL[A-Z]*|OFF-R[A-Z-]*|MODS)$",RegexOptions.IgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        if(inventory>=2)return true;
        if(!verifiedPhoneAuthors&&reading.Lines.Any(line=>IsDialogue(line.Text)))return true;
        return reading.Lines.Count>0&&reading.Lines.All(l=>Distance(l.Text));
    }
    public static bool Accepts(Frame crop,Reading reading,CropRegion source,bool located,bool knownPage)
    {
        if(VerifiedConversation(crop,reading,source,knownPage))return true;
        if(Incompatible(reading))return false;
        if(knownPage&&reading.Lines.Any(l=>l.Box is {} b&&l.Text.Count(char.IsLetter)>=6&&ContrastingInk(crop,b)))return true;
        var cells=reading.Lines.Where(l=>l.Box is not null).ToArray();
        var measured=cells.Select(c=>(Line:c,Surface:SpatialText.HasMessageSurface(crop,c.Box!.Value))).ToArray();
        var bodies=measured.Where(c=>PhonePanelTracker.Body(new(c.Line.Text,"",c.Line.Box!.Value,"#FFFFFF","#20232A",.03,c.Surface))).ToArray();
        // A bright map around a dark mission tooltip passes the broad screen-colour test.
        // Neither a generic header nor an old phone page may bypass the message pixels.
        if(bodies.Length==0||bodies.All(c=>!c.Surface))return false;
        var header=cells.Any(c=>c.Box!.Value.Top<.22&&!c.Text.Contains(':')&&c.Text.Count(char.IsLetter)>=2&&(!c.Text.Where(char.IsLetter).All(char.IsUpper)||ArabicGameNames.Speaker(c.Text) is not null));
        var precise=(source.Right-source.Left)*(source.Bottom-source.Top)<=.45||crop.Height>=crop.Width*1.2;
        // Group chats contain sender/member labels and text at bubble edges. One
        // dark sample must not veto the whole verified page. Still require two
        // measured message bodies, a header and bounded phone geometry.
        if(bodies.Any(c=>!c.Surface)&&!(header&&bodies.Count(c=>c.Surface)>=2&&(located||precise)))return false;
        // Recorded NO/NO soon on scenery repeatedly claimed the bike card.
        // A short isolated word needs an established page, not just a pale pixel.
        if(cells.Length==1&&!knownPage&&cells[0].Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<3
            &&(cells[0].Text.Where(char.IsLetter).All(char.IsUpper)||!Regex.IsMatch(cells[0].Text,@"[.!?…]\s*$")))return false;
        if(!header&&bodies.All(c=>c.Line.Text.Where(char.IsLetter).All(char.IsUpper))&&!bodies.All(c=>Regex.IsMatch(c.Line.Text.Trim(),@"^(?:OK|YES|NO)$",RegexOptions.IgnoreCase)))return false;
        if(SpatialText.IsConversation(reading)||knownPage)return true;
        if(cells.Length==1)return located||precise;
        return located||precise&&crop.Height>=crop.Width*.9;
    }
    private static bool ContrastingInk(Frame crop,TextBox box){var bg=SpatialText.Sample(crop,box);int hits=0;for(int y=Math.Max(0,(int)(box.Top*crop.Height));y<Math.Min(crop.Height,box.Bottom*crop.Height);y+=2)for(int x=Math.Max(0,(int)(box.Left*crop.Width));x<Math.Min(crop.Width,box.Right*crop.Width);x+=2){int i=y*crop.Stride+x*4;if(Math.Max(Math.Abs(crop.Pixels[i]-bg[2]),Math.Max(Math.Abs(crop.Pixels[i+1]-bg[1]),Math.Abs(crop.Pixels[i+2]-bg[0])))>50&&++hits>=4)return true;}return false;}
    public static bool VerifiedConversation(Frame crop,Reading reading,CropRegion? source=null,bool knownPage=false)
    {
        if(Incompatible(reading,true))return false;
        var lines=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=2).ToArray();
        return lines.Any(h=>h.Box!.Value.Top<.16&&!h.Text.Contains(':')&&ArabicGameNames.Speaker(h.Text.Trim()) is not null&&SpatialText.HasMessageSurface(crop,h.Box.Value)
            &&lines.Count(l=>l!=h&&l.Box!.Value.Top>h.Box.Value.Bottom+.02&&SpatialText.HasMessageSurface(crop,l.Box.Value))>=2)
            ||source is not null&&CoherentChat(crop,reading,source,knownPage);
    }
    private static bool CoherentChat(Frame crop,Reading reading,CropRegion source,bool knownPage)
    {
        // Dark chats can have zero bright surfaces. Require a narrow user ROI,
        // a real contact and separate messages instead of admitting all dark text.
        var lines=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=2).OrderBy(l=>l.Box!.Value.Top).ToArray();
        // A group title is not a character name. Its separate member count,
        // aligned message rows and visible ink establish the phone even when
        // its grey bubbles fall below the bright-surface threshold.
        var members=lines.Take(3).FirstOrDefault(l=>l.Box!.Value.Top<.22&&Regex.IsMatch(l.Text.Trim(),@"^[2-9][0-9]{0,2}\s+Members?$|^1[0-9]{1,2}\s+Members?$",RegexOptions.IgnoreCase));
        if(members is not null&&lines.Any(l=>l!=members&&l.Box!.Value.Bottom<=members.Box!.Value.Top+.01&&l.Text.Length<=60&&!l.Text.Contains(':'))){
            var messages=lines.Where(l=>l.Box!.Value.Top>members.Box!.Value.Bottom+.02&&PhonePanelTracker.Body(new(l.Text,"",l.Box.Value,"#FFFFFF","#20232A",.03))).ToArray();
            if(messages.Length>=3&&messages.Sum(l=>l.Text.Count(char.IsLetter))>=50&&messages.Count(l=>ContrastingInk(crop,l.Box!.Value))>=2){var bounds=messages.Select(l=>l.Box!.Value).Append(members.Box!.Value).Aggregate((a,b)=>a.Union(b));if(crop.Height>=crop.Width*1.1||(bounds.Right-bounds.Left)<.65&&(bounds.Bottom-bounds.Top)*crop.Height>=(bounds.Right-bounds.Left)*crop.Width*.9)return true;}
        }
        if(crop.Height<crop.Width*.95||(source.Right-source.Left)*(source.Bottom-source.Top)>.45)return false;
        if(lines.Take(2).Any(l=>Regex.IsMatch(l.Text.Trim(),@"^(?:SETTINGS|GRAPHICS|CONTROLS|PROGRESS|BRIEF)$",RegexOptions.IgnoreCase)))return false;
        var contact=lines.Take(2).FirstOrDefault(l=>l.Box!.Value.Top<.35&&!l.Text.Contains(':')&&ArabicGameNames.Speaker(l.Text.Trim()) is not null);
        var bodies=lines.Where(l=>l!=contact&&PhonePanelTracker.Body(new(l.Text,"",l.Box!.Value,"#FFFFFF","#20232A",.03))&&(contact is null||l.Box!.Value.Top>contact.Box!.Value.Bottom)).ToArray();
        int groups=0;double bottom=0,height=0;
        foreach(var l in bodies){var b=l.Box!.Value;if(groups==0||b.Top-bottom>Math.Max(height,b.Bottom-b.Top)*.65)groups++;bottom=b.Bottom;height=b.Bottom-b.Top;}
        if((contact is not null||knownPage)&&bodies.Length>=3&&groups>=3)return true;
        // A partial white chat may omit its contact; a prose map paragraph cannot
        // qualify without separated questions, short replies and bright messages.
        return contact is null&&bodies.Length>=6&&groups>=3&&bodies.Count(l=>l.Text.Contains('?'))>=2
            &&bodies.Any(l=>l.Text.Contains('?')&&l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length<=3)
            &&bodies.Count(l=>SpatialText.HasMessageSurface(crop,l.Box!.Value))>=bodies.Length*.65;
    }
    public static string Describe(Frame crop,Reading reading,bool located)
    {
        var cells=reading.Lines.Where(l=>l.Box is not null).ToArray();
        var surfaces=cells.Count(l=>SpatialText.HasMessageSurface(crop,l.Box!.Value));
        var headers=cells.Count(l=>l.Box!.Value.Top<.22&&!l.Text.Contains(':')&&l.Text.Count(char.IsLetter)>=2&&!l.Text.Where(char.IsLetter).All(char.IsUpper));
        return $"phone_evidence: lines={reading.Lines.Count}; surfaces={surfaces}; headers={headers}; located={located}; crop={crop.Width}x{crop.Height}; incompatible={Incompatible(reading)}";
    }
}
