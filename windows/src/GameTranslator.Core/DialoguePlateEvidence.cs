// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

internal static partial class DialoguePlateEvidence
{
    [GeneratedRegex(@"^[A-Z0-9]{2,8}(?:[ -][A-Z0-9]{1,5})?$",RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    internal static Reading WithoutPlates(Reading reading,Frame frame,TextBox area)
    {
        List<TextLine>? kept=null;
        for(int i=0;i<reading.Lines.Count;i++){
            var line=reading.Lines[i];
            if(IsPlate(line,frame,area))kept ??= reading.Lines.Take(i).ToList();
            else kept?.Add(line);
        }
        return kept is null ? reading : new Reading(kept);
    }

    private static bool IsPlate(TextLine line,Frame frame,TextBox area)
    {
        if(line.Box is not {} local)return false;
        var text=line.Text.Trim();
        if(text.Length is <4 or >10||!Identifier().IsMatch(text)||!text.Any(char.IsAsciiLetter))return false;
        // Mixed short identifiers are stronger evidence. An all-letter token
        // additionally has to look like a compact uppercase registration mark.
        if(!text.Any(char.IsAsciiDigit)&&(text.Length<6||text.Contains(' ')))return false;
        var box=local.PlacedIn(area);var center=(box.Left+box.Right)/2;
        if(center is <.30 or >.70||box.Top<.54||box.Bottom>.97||
            box.Right-box.Left is <=0 or >.085||box.Bottom-box.Top is <=0 or >.026)return false;
        var backing=SpatialText.Sample(frame,box);
        if(backing.Min()<145||backing.Max()-backing.Min()>68)return false;
        // Dark marks on a pale surface, not a white caption over the game.
        int dark=0,bright=0,total=0;
        for(int y=0;y<7;y++)for(int x=0;x<15;x++){
            var pixel=SpatialText.Pixel(frame,(int)((box.Left+(box.Right-box.Left)*(x+.5)/15)*frame.Width),
                (int)((box.Top+(box.Bottom-box.Top)*(y+.5)/7)*frame.Height));
            if(pixel.Max()<backing.Min()-45)dark++;
            if(pixel.Min()>backing.Min()-25)bright++;
            total++;
        }
        return dark>=3&&bright>=total*.60;
    }
}
