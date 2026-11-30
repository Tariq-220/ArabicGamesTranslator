// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

public static class NotificationReadingEvidence
{
    public static bool Accepts(Frame crop,Reading reading,Func<string,TextBox,bool>? isDialogue=null)
    {
        if(PhoneReadingEvidence.Incompatible(reading,true))return false;
        var rows=reading.Lines.Where(l=>l.Box is not null&&l.Text.Count(char.IsLetter)>=2).OrderBy(l=>l.Box!.Value.Top).ToArray();
        if(rows.Length==0||rows.Length>16||rows.Any(l=>!SpatialText.HasMessageSurface(crop,l.Box!.Value)||(isDialogue?.Invoke(l.Text,l.Box!.Value)??false)))return false;
        var title=rows[0].Text.Trim();
        if(rows.Length==1)return Regex.IsMatch(title,@"^(?:Map updated|Mission passed|Transaction complete)[.!]?$",RegexOptions.IgnoreCase);
        if(Regex.IsMatch(title,@"^(?:Hey|Hi|Hello|Okay|OK|Yes|No|Wait|Done|Thanks|Sorry|New messages?)$",RegexOptions.IgnoreCase))return false;
        var author=!title.Contains(':')&&title.Length<=45&&(ArabicGameNames.Speaker(title) is not null||Regex.IsMatch(title,@"^[A-Z][a-z]+(?: [A-Z][a-z]+){0,2}$"));
        return author&&rows.Skip(1).Any(l=>l.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=3);
    }
}
