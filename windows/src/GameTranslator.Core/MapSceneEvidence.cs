// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>A dark paragraph is not proof of the pause map: an open phone can
/// contain the same colours and prose. Require the English GTA VI navigation.</summary>
public static class MapSceneEvidence
{
    public static bool Required(string? game)=>Regex.IsMatch(game?.Trim()??"",@"^(?:GTA\s*(?:6|VI)|Grand Theft Auto VI)$",RegexOptions.IgnoreCase);
    private static string SidebarKey(TextLine line)=>Regex.Replace(line.Text.Trim().ToUpperInvariant(),@"[^A-Z]+", " ").Trim();
    private static string RobberyKey(TextLine line)=>SidebarKey(line) is "ROB BERIES" ? "ROBBERIES" : SidebarKey(line);
    private static bool RobberyMarker(TextLine line)=>RobberyKey(line) is "ROBBERIES" or "TARGETS" or "SPEAK TO YASMANI FOR WORK"
        or "RANDY S WISH LIST" or "DUNK S ROBBERY TIPS" or "TAKE OUT KITTY LITTER" or "ILLEGAL OPERATIONS"
        or "BANK JOBS" or "BIG BANK JOBS" or "PAYDAY LOANS" or "TOWABLE ATMS";
    private static bool RobberySidebarLine(TextLine line)=>line.Box is {Left:<.17,Right:<.40,Bottom:<.98}&&RobberyMarker(line);
    internal static bool RobberySidebar(Reading reading)
    {
        var lines=reading.Lines.Where(RobberySidebarLine).ToArray();
        return lines.Any(l=>l.Box!.Value.Top<.30&&RobberyKey(l)=="ROBBERIES")
            &&lines.Select(RobberyKey).Distinct().Count()>=3
            &&lines.Max(l=>l.Box!.Value.Left)-lines.Min(l=>l.Box!.Value.Left)<.12;
    }
    public static IEnumerable<TextLine> Anchors(Reading reading)
    {
        bool robberies=RobberySidebar(reading);
        return reading.Lines.Where(line=>robberies&&RobberySidebarLine(line)||
            Regex.IsMatch(line.Text,@"\b(?:MAP|BRIEF|PROGRESS)\b",RegexOptions.IgnoreCase)
            ||SidebarKey(line) is "STORY" or "OPTIONAL" or "VCIA TAKEDOWN" or "JASON ONLY" or "LUCIA ONLY");
    }
    public static IEnumerable<TextLine> ControlAnchors(Reading reading)=>reading.Lines.Where(l=>Regex.IsMatch(l.Text.Trim(),@"^(?:RECENTER|2D VIEW|ADD MARKER|SET DESTINATION|CLOSE MENU)(?:\s+(?:[ABXY]|[LR][123TB]?|[LR]S))?$",RegexOptions.IgnoreCase));
    public static bool ControlsPresent(Reading reading)
    {
        var commands=ControlAnchors(reading).ToArray();
        var keys=commands.Select(l=>Regex.Match(l.Text.Trim(),@"^(?:RECENTER|2D VIEW|ADD MARKER|SET DESTINATION|CLOSE MENU)",RegexOptions.IgnoreCase).Value.ToUpperInvariant()).Distinct().ToArray();
        return keys.Length>=3&&keys.Any(k=>k is "ADD MARKER" or "SET DESTINATION")
            &&(commands.All(l=>l.Box is null)||commands.Where(l=>l.Box is not null).Max(l=>l.Box!.Value.Right)-commands.Where(l=>l.Box is not null).Min(l=>l.Box!.Value.Right)<.25);
    }
    public static bool CardPresent(Frame frame,Reading input){var reading=MapFieldText.Split(input);var labels=reading.Lines.Where(l=>MapFieldText.Labels.ContainsKey(l.Text.Trim())).Select(l=>l.Text.Trim().ToUpperInvariant()).Distinct().ToArray();bool prose=reading.Lines.Any(l=>l.Box is {} b&&l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=4&&l.Text.Any(char.IsLower)&&SpatialText.Sample(frame,b).Max()<180);bool title=reading.Lines.Any(l=>l.Text.Count(char.IsLetter)>=5&&SourceCardLayout.MapHeading(l.Text));bool eligibility=reading.Lines.Any(l=>Regex.IsMatch(l.Text.Trim(),@"^[JL]?\s*(?:Jason|Lucia) only$",RegexOptions.IgnoreCase));var headings=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=8&&SourceCardLayout.MapHeading(l.Text)&&l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=2).ToArray();bool mission=headings.Length>=2&&headings.Any(l=>Regex.IsMatch(l.Text,@"\b(?:LAB|FACILITY|APARTMENTS|GARAGE|MOTEL|PLANNING|TAKEDOWN|MISSION)\b",RegexOptions.IgnoreCase))&&headings.Max(l=>l.Box!.Value.Left)-headings.Min(l=>l.Box!.Value.Left)<.18;bool named=reading.Lines.Any(l=>l.Box is {} head&&SourceCardLayout.VerifiedNamedHeading(l.Text)&&
        SpatialText.Sample(frame,head).Max()<155&&reading.Lines.Any(line=>line!=l&&line.Box is {} body&&
            body.Top>=head.Bottom-.005&&body.Top-head.Bottom<.22&&Math.Abs(body.Left-head.Left)<.19&&
            line.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=5&&
            line.Text.Any(char.IsLower)&&SpatialText.Sample(frame,body).Max()<145));
        return prose&&(named||labels.Length>=2||title&&reading.Lines.Any(line=>Regex.IsMatch(line.Text.Trim(),@"^\$?\s*NO VEHICLE TO SELL$",RegexOptions.IgnoreCase))||mission||title&&eligibility||title&&labels.Contains("GOAL")&&reading.Lines.Any(l=>MapFieldText.NumericToken(l.Text)));}
    // Only use against a recently, independently verified map card. Exact
    // heading + prose and nearby dark text boxes tolerate animation behind
    // the card without making arbitrary dark phone prose map evidence.
    internal static bool SameProvenCard(Frame frame,Reading previous,Reading current)
    {
        static string Key(string value)=>TextMatch.Normalize(MapTextPieces.CleanRow(value));
        static bool Heading(TextLine line)=>SourceCardLayout.MapHeading(line.Text)&&
            line.Text.Count(char.IsLetter)>=8&&line.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=2;
        static bool Prose(TextLine line)=>Key(line.Text).Length>=24&&
            line.Text.Any(char.IsLower)&&line.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=5;
        static bool Nearby(TextBox a,TextBox b)=>Math.Abs(a.Left-b.Left)<.09&&Math.Abs(a.Top-b.Top)<.09;
        var oldTitle=previous.Lines.FirstOrDefault(Heading);
        var newTitle=current.Lines.FirstOrDefault(Heading);
        if(oldTitle?.Box is not {} a||newTitle?.Box is not {} b||Key(oldTitle.Text)!=Key(newTitle.Text)||
            !Nearby(a,b)||SpatialText.Sample(frame,b).Max()>=155)return false;
        return current.Lines.Any(line=>Prose(line)&&line.Box is {} box&&box.Top>=b.Bottom-.005&&
            SpatialText.Sample(frame,box).Max()<145&&previous.Lines.Any(old=>Prose(old)&&old.Box is {} oldBox&&
                Nearby(oldBox,box)&&Key(old.Text)==Key(line.Text)));
    }
    internal static (CropRegion Bounds,Reading Reading)? FindCard(Frame frame,Reading input)
    {
        var dark=input.Lines.Where(line=>line.Box is {} box&&SpatialText.Sample(frame,box).Max()<180)
            .OrderBy(line=>line.Box!.Value.Top).Take(40).ToArray();
        foreach(var title in dark.Where(line=>line.Text.Count(char.IsLetter)>=8&&SourceCardLayout.MapHeading(line.Text))){
            var anchor=title.Box!.Value;
            var rows=dark.Where(line=>line.Box is {} b&&b.Top>=anchor.Top-.008&&b.Bottom<anchor.Top+.52&&
                Math.Abs(b.Left-anchor.Left)<.065).Take(12).ToArray();
            if(rows.Length<2||!CardPresent(frame,new Reading(rows)))continue;
            var nearby=input.Lines.Where(line=>line.Box is {} b&&MapFieldText.Role(line.Text)=="field-value"&&
                rows.Any(row=>row.Box is {} l&&Math.Abs((b.Top+b.Bottom-l.Top-l.Bottom)/2)<(l.Bottom-l.Top)*.65));
            var all=rows.Concat(nearby).Distinct().ToArray();
            var united=all.Select(line=>line.Box!.Value).Aggregate((first,next)=>first.Union(next));
            double l=Math.Max(0,united.Left-.012),r=Math.Min(1,united.Right+.015);
            double t=Math.Max(0,united.Top-.012),b=Math.Min(1,united.Bottom+.018);
            TextBox Project(TextBox box)=>new((box.Left-l)/(r-l),(box.Top-t)/(b-t),(box.Right-l)/(r-l),(box.Bottom-t)/(b-t));
            return (new(t,b,l,r),new Reading(all.Select(line=>line with{Box=Project(line.Box!.Value),
                LineHeight=line.LineHeight/(b-t),Words=line.Words?.Select(word=>word with{Box=Project(word.Box)}).ToArray()})));
        }
        return null;
    }

    public static bool Present(Reading header)
    {
        if(RobberySidebar(header))return true;
        var tabs=header.Lines.Where(l=>!Regex.IsMatch(Regex.Replace(l.Text,@"\b(?:Jason\s*&\s*Lucia|MAP|BRIEF|PROGRESS|LB|RB|L1|R1)\b","",RegexOptions.IgnoreCase),@"[A-Za-z]"));
        foreach(var map in tabs.Where(l=>Regex.IsMatch(l.Text,@"\bMAP\b",RegexOptions.IgnoreCase)))
            foreach(var tab in tabs.Where(l=>Regex.IsMatch(l.Text,@"\b(?:BRIEF|PROGRESS)\b",RegexOptions.IgnoreCase)))
                if(map.Box is not {} a||tab.Box is not {} b||Math.Abs((a.Top+a.Bottom-b.Top-b.Bottom)/2)<=Math.Max(a.Bottom-a.Top,b.Bottom-b.Top))return true;
        // The mission map in the supplied capture has no MAP/BRIEF strip.
        // Its left sidebar is equally specific; three exact, aligned UI labels
        // are required so ordinary phone prose cannot assert map ownership.
        var sidebar=header.Lines.Where(l=>SidebarKey(l) is "STORY" or "OPTIONAL" or "VCIA TAKEDOWN" or "JASON ONLY" or "LUCIA ONLY")
            .Where(l=>l.Box is not {} b||b.Left<.4&&b.Right-b.Left<.55).ToArray();
        return sidebar.Select(SidebarKey).Distinct().Count()>=3&&sidebar.Any(l=>SidebarKey(l)=="STORY")
            &&(sidebar.All(l=>l.Box is null)||sidebar.Where(l=>l.Box is not null).Max(l=>l.Box!.Value.Left)-sidebar.Where(l=>l.Box is not null).Min(l=>l.Box!.Value.Left)<.12);
    }
}
