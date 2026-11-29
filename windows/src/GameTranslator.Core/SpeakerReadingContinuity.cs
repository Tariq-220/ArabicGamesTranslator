// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Repair a noisy/missing label only when a recently confirmed speaker said the identical body.
/// Never infer a speaker for a new sentence or replace a different known speaker.</summary>
public sealed class SpeakerReadingContinuity
{
    private string speaker="",body="";private long confirmedAt=long.MinValue/2;
    public string Filter(string source,long now)
    {
        source=ArabicGameNames.NormalizeSpeakerLabels(source);
        var (label,text)=CaptionAppearance.SplitSpeaker(source);
        var name=label.Trim().TrimEnd(':','：').Trim();
        var normalized=TextMatch.Normalize(text)+(text.Contains('?')?"?":"");
        if(name.Length>0&&ArabicGameNames.Speaker(name) is not null){
            speaker=name;body=normalized;confirmedAt=now;return source;
        }
        if(speaker.Length==0||now-confirmedAt>1500||normalized.Length<8||normalized!=body)return source;
        if(name.Length==0||NearRecentLabel(name,speaker)||RecordedLostLocalsLabel(name,speaker)){confirmedAt=now;return speaker+": "+text;}
        return source;
    }
    public void Reset(){speaker="";body="";confirmedAt=long.MinValue/2;}
    // Recorded "Locals" -> "Is" truncation. This is deliberately contextual:
    // never interpret an isolated "Is" label as Locals without the identical body.
    private static bool RecordedLostLocalsLabel(string damaged,string confirmed)=>ArabicGameNames.CanonicalSpeaker(confirmed.TrimEnd(':','：')).Equals("Locals",StringComparison.OrdinalIgnoreCase)&&damaged.TrimEnd(':','：').Trim() is "Is" or "ls";
    private static bool NearRecentLabel(string damaged,string confirmed)
    {
        if(OneEdit(damaged,confirmed))return true;
        var a=string.Concat(damaged.Normalize(System.Text.NormalizationForm.FormD).Where(char.IsLetterOrDigit)).ToLowerInvariant();var b=string.Concat(confirmed.Normalize(System.Text.NormalizationForm.FormD).Where(char.IsLetterOrDigit)).ToLowerInvariant();
        // Two-edit recovery is limited to an extra leading OCR fragment plus
        // one damaged glyph (Ikaul/Raul, TVago/Yago), never another normal name.
        return b.Length>=4&&a.Length==b.Length+1&&"itlo".Contains(a[0])&&OneEdit(a[1..],b);
    }
    internal static bool OneEdit(string first,string second)
    {
        var a=string.Concat(first.Where(char.IsLetterOrDigit)).ToLowerInvariant();var b=string.Concat(second.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        if(Math.Abs(a.Length-b.Length)>1)return false;
        int i=0,j=0,changes=0;
        while(i<a.Length&&j<b.Length){if(a[i]==b[j]){i++;j++;continue;}if(++changes>1)return false;if(a.Length>=b.Length)i++;if(b.Length>=a.Length)j++;}
        return changes+(a.Length-i)+(b.Length-j)<=1;
    }
    internal static bool CorrectsLabel(string newer,string previous)
    {
        var(a,x)=CaptionAppearance.SplitSpeaker(newer);var(b,y)=CaptionAppearance.SplitSpeaker(previous);
        if(a.Length==0||b.Length==0||TextMatch.Normalize(x)!=TextMatch.Normalize(y)||x.Contains('?')!=y.Contains('?'))return false;
        var known=ArabicGameNames.Speaker(a.TrimEnd(':','：'));var before=ArabicGameNames.Speaker(b.TrimEnd(':','：'));
        return known is not null&&before is null&&(NearRecentLabel(b,a)||RecordedLostLocalsLabel(b,a));
    }
}
