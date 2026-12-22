// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
using System.Globalization;
using System.Text;
namespace GameTranslator.Core;

/// <summary>Area geometry alone is not evidence of a mission or map description.</summary>
public static class AuxiliaryReadingEvidence
{
    private static readonly Regex TailNoise=new(@"(?<=[.!?])\s+(?=[^\r\n]{0,24}[•|_])(?:[•|_\s]*[B-HJ-Zb-hj-z]['’]?\s*){2,6}$",RegexOptions.CultureInvariant);
    public static string CleanOcrTail(string text)=>TailNoise.Replace(text,"");
    public static bool IsControl(string text)
    {
        if(ButtonPrompts.IsPrompt(text))return true;
        if(Regex.IsMatch(text.Trim(),@"^INVITE\s*(?:JASON|LUCIA)\s*[O0XABY]$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return true;
        var plain=string.Concat(text.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark));
        plain=Regex.Replace(plain,@"[^A-Za-z0-9()]+"," ").Trim();
        if(Regex.IsMatch(plain,@"^PHOTO\s+STUD(?:IO?)?\s*\(?$|^(?:DECAL|STYLE|STYL)\s*\(?\s*\d*\s*\)?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return true;
        return Regex.IsMatch(plain,
            @"^(?:(?:EXIT|BACK|BICK|SELECT|SELEC|SELEI|PHOTO STUDIO|PHOTO STIJDIO|PHOTO MODE|SURFACE|RESTORE|ALL[O0]?|DEFAUL[T]?[O0]?|PAUSE PREVIEW|O|X|A|B|Y|LB|RB|LT|RT|L[123]|R[123])(?:\s+|$))+$|^(?:TO TRUNK|TAKE (?:AMMO )?PACK)\s*\(\d+\)\s*[OX]?$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    public static Reading Select(Reading reading,ReadingAreaKind kind)
    {
        var cleaned=reading.Lines.Select(l=>l with{Text=CleanOcrTail(l.Text)}).Where(l=>kind!=ReadingAreaKind.Notification||!Regex.IsMatch(l.Text.Trim(),@"^(?:BUY|8iJy)\s+[O0]\s+(?:BACK|BICK)\s+[O0]$",RegexOptions.IgnoreCase)).ToArray();
        if(!cleaned.SequenceEqual(reading.Lines))reading=new Reading(cleaned);
        if(kind is not (ReadingAreaKind.Instructions or ReadingAreaKind.MapCard))return reading;
        if(reading.Lines.Count(l=>Regex.IsMatch(l.Text.Trim(),@"^(?:Third Party Notices|Privacy & Cookies|Terms of Use)$",RegexOptions.IgnoreCase))>=2)return Reading.Empty;
        if(kind==ReadingAreaKind.MapCard)reading=new Reading(reading.Lines.Select(l=>l with{Text=MapTextPieces.CleanRow(l.Text)}));
        var result=new Reading(reading.Lines.Where(l=>(!IsControl(l.Text)||kind==ReadingAreaKind.MapCard&&MapFieldText.Role(l.Text)=="field-label")&&!PhoneReadingEvidence.IsDialogue(l.Text)&&(l.Text.Count(char.IsLetter)>=2||kind==ReadingAreaKind.MapCard&&(MapFieldText.Value(l.Text)||MapFieldText.NumericToken(l.Text)&&l.Box is {} valueBox&&reading.Lines.Any(label=>label.Text.Trim().Equals("GOAL",StringComparison.OrdinalIgnoreCase)&&label.Box is {} goalBox&&Math.Abs((valueBox.Top+valueBox.Bottom-goalBox.Top-goalBox.Bottom)/2)<Math.Max(valueBox.Bottom-valueBox.Top,goalBox.Bottom-goalBox.Top))))&&
            (kind!=ReadingAreaKind.Instructions||!Regex.IsMatch(l.Text.Trim(),@"^[•·\s]*(?:a\s*)?ct$|^NIN$",RegexOptions.IgnoreCase))));
        if(kind!=ReadingAreaKind.MapCard)return result;
        // A dark patch behind a vehicle/name/HUD is insufficient. A map description has prose;
        // its header may be outside the user's crop. Preserve all rows when prose is present.
        var prose=result.Lines.Any(l=>Regex.Matches(l.Text,@"[A-Za-z]{2,}") is {Count:>=3} words&&words.Any(w=>w.Value.Any(char.IsLower)));
        return prose?result:Reading.Empty;
    }
}
