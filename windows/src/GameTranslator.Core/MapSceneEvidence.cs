// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>A dark paragraph is not proof of the pause map: an open phone can
/// contain the same colours and prose. Require the English GTA VI navigation.</summary>
public static class MapSceneEvidence
{
    public static bool Required(string? game)=>Regex.IsMatch(game?.Trim()??"",@"^(?:GTA\s*(?:6|VI)|Grand Theft Auto VI)$",RegexOptions.IgnoreCase);
    public static bool Present(Reading header)
    {
        foreach(var map in header.Lines.Where(l=>Regex.IsMatch(l.Text,@"\bMAP\b")))
            foreach(var tab in header.Lines.Where(l=>Regex.IsMatch(l.Text,@"\b(?:BRIEF|PROGRESS)\b")))
                if(map.Box is not {} a||tab.Box is not {} b||Math.Abs((a.Top+a.Bottom-b.Top-b.Bottom)/2)<=Math.Max(a.Bottom-a.Top,b.Bottom-b.Top))return true;
        return false;
    }
}
