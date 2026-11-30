// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Remove only recorded detached capture marks, never an ordinary word,
/// number, negation, URL or the question that distinguishes two turns.</summary>
public static class DialogueOcrArtifacts
{
    public static string Clean(string text)=>string.Join('\n',text.Split('\n').Select(CleanRow));
    private static string CleanRow(string row)
    {
        row=Regex.Replace(row,@"^fkaul;\s+","Raul: ");
        row=Regex.Replace(row,@"^:+(?=[A-Za-z][A-Za-z' -]{1,39}:\s)","");
        if(Regex.Matches(row,@"[A-Za-z]{2,}").Count<3||Regex.IsMatch(row,@"://|www\.",RegexOptions.IgnoreCase))return row;
        row=Regex.Replace(row,@"(?<=[.!?])(?:[„«»“”]l|l{2,3})\s*$","");
        row=Regex.Replace(row,@"(?<=[!?])l\s*$","");
        row=Regex.Replace(row,@"(?<=[.!?])\s+(?:KS\.|DS—)\s*$","");
        row=Regex.Replace(row,@"(?<verb>\b(?:[Pp]ump|[Rr]espect))\s+i[EV](?<end>[.!?…]*)$","${verb} it${end}");
        row=Regex.Replace(row,@"(?<=[A-Za-z]{4})\+l\s*$","");
        if(!row.Contains('['))row=Regex.Replace(row,@"(?<=[.!?])\]\s*$","");
        return row;
    }
}
