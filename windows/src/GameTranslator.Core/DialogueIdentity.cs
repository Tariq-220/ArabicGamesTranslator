// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using System.Text;
namespace GameTranslator.Core;

/// <summary>Exact single-turn identity despite an omitted label or punctuation OCR.
/// No fuzzy body matching: new wording, numbers, questions and distinct speakers survive.</summary>
internal static class DialogueIdentity
{
    public static bool SameUtterance(string first,string second)
    {
        if(first.Contains('\n')||second.Contains('\n'))return false;
        var(a,x)=CaptionAppearance.SplitSpeaker(first);var(b,y)=CaptionAppearance.SplitSpeaker(second);
        var body=TextMatch.Normalize(x);
        if(body.Length<8||body!=TextMatch.Normalize(y)||Question(x)!=Question(y))return false;
        return a.Length==0||b.Length==0||Name(a)==Name(b);
    }
    private static bool Question(string text)=>text.Contains('?')||text.Contains('؟');
    private static string Name(string label)=>string.Concat(ArabicGameNames.CanonicalSpeaker(label.TrimEnd(':','：')).Normalize(NormalizationForm.FormD)
        .Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}
