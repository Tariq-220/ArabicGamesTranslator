// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>A dark paragraph is not proof of the pause map: an open phone can
/// contain the same colours and prose. Require the English GTA VI navigation.</summary>
public static class MapSceneEvidence
{
    public static bool Required(string? game)=>Regex.IsMatch(game?.Trim()??"",@"^(?:GTA\s*(?:6|VI)|Grand Theft Auto VI)$",RegexOptions.IgnoreCase);
    private static string SidebarKey(TextLine line)=>Regex.Replace(line.Text.Trim().ToUpperInvariant(),@"[^A-Z]+", " ").Trim();
    public static IEnumerable<TextLine> Anchors(Reading reading)=>reading.Lines.Where(line=>
        Regex.IsMatch(line.Text,@"\b(?:MAP|BRIEF|PROGRESS)\b",RegexOptions.IgnoreCase)
        ||SidebarKey(line) is "STORY" or "OPTIONAL" or "VCIA TAKEDOWN" or "JASON ONLY" or "LUCIA ONLY");
    public static IEnumerable<TextLine> ControlAnchors(Reading reading)=>reading.Lines.Where(l=>Regex.IsMatch(l.Text.Trim(),@"^(?:RECENTER|2D VIEW|ADD MARKER|SET DESTINATION|CLOSE MENU)(?:\s+(?:[ABXY]|[LR][123TB]?|[LR]S))?$",RegexOptions.IgnoreCase));
    public static bool ControlsPresent(Reading reading)
    {
        var commands=ControlAnchors(reading).ToArray();
        var keys=commands.Select(l=>Regex.Match(l.Text.Trim(),@"^(?:RECENTER|2D VIEW|ADD MARKER|SET DESTINATION|CLOSE MENU)",RegexOptions.IgnoreCase).Value.ToUpperInvariant()).Distinct().ToArray();
        return keys.Length>=3&&keys.Any(k=>k is "ADD MARKER" or "SET DESTINATION")
            &&(commands.All(l=>l.Box is null)||commands.Where(l=>l.Box is not null).Max(l=>l.Box!.Value.Right)-commands.Where(l=>l.Box is not null).Min(l=>l.Box!.Value.Right)<.25);
    }
    public static bool Present(Reading header)
    {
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
