// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Accept a left-side tutorial paragraph only when the lines share a dark panel.</summary>
internal static class TipReading
{
    public static Reading Select(Frame crop, Reading reading)
    {
        var lines = reading.Lines.Where(line => line.Box is { } bounds &&
            SpatialText.HasDarkBackground(crop, bounds) && line.Text.Any(char.IsLetter) &&
            !PhoneReadingEvidence.IsDialogue(line.Text) && ControlPrompts.Ready(line.Text) is null)
            .OrderBy(line => line.Box!.Value.Top).ToArray();
        if(lines.Length<2)return Reading.Empty;

        var paragraph=new List<TextLine>{lines[0]};
        var bounds=lines[0].Box!.Value;
        foreach(var line in lines.Skip(1)){
            var next=line.Box!.Value;
            if(next.Top-bounds.Bottom>1.2*(next.Bottom-next.Top)||
                Math.Abs(next.Left-bounds.Left)>.09)break;
            paragraph.Add(line);
            bounds=bounds.Union(next);
        }

        string text=string.Join(" ",paragraph.Select(line=>line.Text.Trim()));
        return paragraph.Count>=2&&text.Length is >=26 and <=500
            ? new Reading([new TextLine(text,bounds)]) : Reading.Empty;
    }
}
