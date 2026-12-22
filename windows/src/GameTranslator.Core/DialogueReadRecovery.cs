// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Keep actual subtitle rows separate from small, damaged HUD/ticker
/// fragments. Recovery operates only inside the configured dialogue region.</summary>
internal static class DialogueReadRecovery
{
    private static readonly Regex MarkedFragment=new(@"^\s*[-–—•·_*\u0022]+\s*",RegexOptions.CultureInvariant);
    private static readonly Regex ShortGarbage=new(@"\b(?:[bcdfghjklmnpqrstvwxyz]{2}|[a-z]+[A-Z]+)\b",RegexOptions.CultureInvariant);
    private static int Words(string value)=>Regex.Matches(value,@"[A-Za-z]{2,}").Count;
    private static bool Strong(TextLine line)=>Words(line.Text)>=4&&OcrNoise.Score(line.Text)>8&&!OcrNoise.LooksGarbled(line.Text);
    private static bool SuspectFragment(TextLine line)
    {
        var text=line.Text.Trim();
        return CaptionAppearance.SplitSpeaker(text).Name.Length==0&&ArabicGameNames.Speaker(text) is null&&
            Words(text)<=3&&!SubtitleStabilizer.EndsSentence(text)&&MarkedFragment.IsMatch(text)&&
            (ShortGarbage.IsMatch(text)||OcrNoise.LooksGarbled(text)||!SubtitleStabilizer.LooksClean(text));
    }
    internal static Reading Prune(Reading reading, TextBox area)
    {
        if(reading.Lines.Count<2)return reading;
        var strong=reading.Lines.Where(Strong).ToArray();
        if(strong.Length==0)return reading;
        var bottom=strong.Last();
        if(bottom.Box is {} local)
        {
            var box=local.PlacedIn(area);
            if(Math.Abs((box.Left+box.Right)/2-.5)>.16)return reading;
        }
        bool Remove(TextLine line)
        {
            if(line==bottom)return false;
            if(SuspectFragment(line))return true;
            bool preceding=reading.Lines.TakeWhile(l=>l!=bottom).Contains(line);
            bool unknownLabel=CaptionAppearance.SplitSpeaker(line.Text).Name.Length==0||!PhoneReadingEvidence.IsDialogue(line.Text);
            bool damaged=OcrNoise.LooksGarbled(line.Text)||!SubtitleStabilizer.LooksClean(line.Text)&&
                (line.Text.Count(c=>c>127||c is '*' or '|')>=2||Regex.Matches(line.Text,@"(?:^|\s)[-–—•]+(?:\s|$)").Count>=2);
            if(preceding&&unknownLabel&&Words(bottom.Text)>=5&&damaged&&ArabicGameNames.Speaker(line.Text.Trim()) is null&&
                (line.Box is null&&bottom.Box is null||line.Box is {} lbox&&bottom.Box is {} bbox&&lbox.Top<bbox.Top&&
                 (lbox.Bottom<=bbox.Top+.005||lbox.Bottom-lbox.Top<(bbox.Bottom-bbox.Top)*.70)))return true;
            // In a wide reading box a small ticker row may touch a subtitle.
            // Only remove a measured higher row with convincingly smaller glyphs
            // and damaged OCR; never strip a real wrapped turn or speaker label.
            if(line.Box is not {} b||bottom.Box is not {} anchor||
                b.Bottom>anchor.Top+.003||CaptionAppearance.SplitSpeaker(line.Text).Name.Length>0||
                ArabicGameNames.Speaker(line.Text.Trim()) is not null)return false;
            var h=line.LineHeight??b.Bottom-b.Top;
            var bh=bottom.LineHeight??anchor.Bottom-anchor.Top;
            return h>0&&bh>0&&h<bh*.70&&(OcrNoise.LooksGarbled(line.Text)||h<bh*.55);
        }
        return new Reading(reading.Lines.Where(line=>!Remove(line)));
    }
    internal static bool NeedsRecovery(Reading reading,TextBox area)
    {
        var block=Prune(reading,area).WithoutButtonPrompts().WithoutOcrNoise().SubtitleBlock(area);
        return block.Lines.Count==0||!SpeakerMerge.HasBody(block)||OcrNoise.LooksGarbled(block.Text)||
            block.Lines.All(SuspectFragment)||!Credible(block,area);
    }
    internal static bool Credible(Reading reading,TextBox area)
    {
        var block=Prune(reading,area).WithoutButtonPrompts().WithoutOcrNoise().SubtitleBlock(area);
        return block.Lines.Count>0&&SpeakerMerge.HasBody(block)&&!OcrNoise.LooksGarbled(block.Text)&&
            block.Lines.Any(l=>!SuspectFragment(l)&&(Strong(l)||SubtitleStabilizer.LooksClean(l.Text)&&
             (SubtitleStabilizer.EndsSentence(l.Text)||Words(l.Text)>=3)));
    }
    internal static Reading ReadFocused(ITextReader reader,Frame image,TextBox area)
    {
        // Never change the saved ROI. The lower section of a broad dialogue
        // region is a second pass; a narrow ROI is re-read at higher resolution.
        int y=area.Bottom-area.Top>=.26?(int)(image.Height*.36):0;
        if(image.Height-y<32)return Reading.Empty;
        var sub=new TextBox(0,(double)y/image.Height,1,1);
        var focused=image.Crop(0,y,image.Width,image.Height-y);
        if(Math.Max(focused.Width,focused.Height)<1100)focused=focused.Scaled(2).Fit(1440);
        var raw=reader.ReadLines(focused,false);
        return new Reading(raw.Lines.Select(l=>l with{Box=l.Box?.PlacedIn(sub),
            LineHeight=l.LineHeight*(sub.Bottom-sub.Top),
            Words=l.Words?.Select(w=>w with{Box=w.Box.PlacedIn(sub)}).ToArray()}));
    }
}
