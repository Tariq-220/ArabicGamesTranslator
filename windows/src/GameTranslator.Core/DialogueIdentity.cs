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
        if(first.Contains('\n')||second.Contains('\n')){
            var left=DialogueTurnOverlap.Turns(first);var right=DialogueTurnOverlap.Turns(second);
            return left.Count>0&&left.Count==right.Count&&left.Sum(t=>t.Body.Length)>=8
                &&left.Zip(right).All(p=>p.First.Body==p.Second.Body&&p.First.Question==p.Second.Question
                    &&(p.First.Name.Length==0||p.Second.Name.Length==0||p.First.Name==p.Second.Name));
        }
        var(a,x)=CaptionAppearance.SplitSpeaker(first);var(b,y)=CaptionAppearance.SplitSpeaker(second);
        var body=TextMatch.Normalize(x);
        if(body.Length<8||body!=TextMatch.Normalize(y)||Question(x)!=Question(y))return false;
        return a.Length==0||b.Length==0||Name(a)==Name(b);
    }
    private static bool Question(string text)=>text.Contains('?')||text.Contains('؟');
    internal static string Name(string label)=>string.Concat(ArabicGameNames.CanonicalSpeaker(label.TrimEnd(':','：')).Normalize(NormalizationForm.FormD)
        .Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)).ToLowerInvariant();
}
