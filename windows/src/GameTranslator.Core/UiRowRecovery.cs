// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Local supplementary OCR may fill missing positions, but must not replace primary words.</summary>
public static class UiRowRecovery
{
    private static bool Valid(TextBox b)=>double.IsFinite(b.Left+b.Right+b.Top+b.Bottom)&&b.Left>=0&&b.Right<=1&&b.Top>=0&&b.Bottom<=1&&b.Right>b.Left&&b.Bottom>b.Top;
    private static bool Overlap(TextBox a,TextBox b)=>
        Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left)>=Math.Min(a.Right-a.Left,b.Right-b.Left)*.30&&
        Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top)>=Math.Min(a.Bottom-a.Top,b.Bottom-b.Top)*.40;

    public static Reading Merge(Reading primary,Reading supplemental,ReadingAreaKind kind)
    {
        var rows=primary.Lines.ToList();int added=0;
        foreach(var candidate in supplemental.Lines.Take(64))
        {
            if(candidate.Box is not {} cb||!Valid(cb)||candidate.Text.Length>140||candidate.Text.Count(char.IsLetter)<2)continue;
            int near=rows.FindIndex(r=>r.Box is {} rb&&Valid(rb)&&Overlap(rb,cb));
            if(near>=0){
                // Keep the primary words; restore a missing adjacent controller token only
                // when the other reader independently recognized exactly the same body.
                if(kind==ReadingAreaKind.Controls&&rows[near].Words is {Count:>0} words&&candidate.Words is {Count:>1} tokens){
                    var original=rows[near];var ob=original.Box!.Value;
                    foreach(bool prefix in new[]{true,false}){
                        var glyph=prefix?tokens[0]:tokens[^1];
                        if(glyph.Text is not ("A" or "B" or "X" or "Y")||!Valid(glyph.Box)||(prefix?glyph.Box.Right>ob.Left+.006:glyph.Box.Left<ob.Right-.006))continue;
                        var body=prefix?tokens.Skip(1):tokens.Take(tokens.Count-1);
                        if(TextMatch.Normalize(string.Join(' ',body.Select(w=>w.Text)))!=TextMatch.Normalize(original.Text))continue;
                        rows[near]=original with{Text=prefix?glyph.Text+" "+original.Text:original.Text+" "+glyph.Text,Box=ob.Union(glyph.Box),Words=prefix?[glyph,..words]:[..words,glyph]};
                        break;
                    }
                }
                continue;
            }
            if(added>=16)continue;
            rows.Add(candidate);added++;
        }
        return new Reading(rows.OrderBy(r=>r.Box?.Top??0).ThenBy(r=>r.Box?.Left??0));
    }

    public static bool SamePixels(Frame a,Frame b)=>a.Width==b.Width&&a.Height==b.Height&&a.Stride==b.Stride&&a.Pixels.AsSpan().SequenceEqual(b.Pixels);

    public static Reading UnchangedRows(Frame prior,Frame current,Reading previous)
    {
        if(prior.Width!=current.Width||prior.Height!=current.Height)return Reading.Empty;
        return new Reading(previous.Lines.Take(64).Where(line=>line.Box is {} b&&Valid(b)&&SameRow(b)));
        bool SameRow(TextBox b){
            int l=Math.Max(0,(int)Math.Floor(b.Left*current.Width)-2),r=Math.Min(current.Width,(int)Math.Ceiling(b.Right*current.Width)+2);
            int t=Math.Max(0,(int)Math.Floor(b.Top*current.Height)-2),limit=Math.Min(current.Height,(int)Math.Ceiling(b.Bottom*current.Height)+2);
            if(r-l<2||limit-t<2||(long)(r-l)*(limit-t)>120000)return false;
            for(int y=t;y<limit;y++)if(!prior.Pixels.AsSpan(y*prior.Stride+l*4,(r-l)*4).SequenceEqual(current.Pixels.AsSpan(y*current.Stride+l*4,(r-l)*4)))return false;
            return true;
        }
    }
}
