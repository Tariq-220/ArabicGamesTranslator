// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>A reusable dialogue look, not a card, OCR configuration, or translation policy.</summary>
public sealed record DialogueStyleSnapshot(int FontSize,int Background,CaptionAppearance Appearance)
{
    public static DialogueStyleSnapshot From(ReadingArea area)=>
        new(area.FontSize,area.Background,(area.Appearance??ReadingArea.DefaultAppearance(ReadingAreaKind.Dialogue)).Validate());

    public ReadingArea ApplyTo(ReadingArea current)
    {
        if(current.Kind!=ReadingAreaKind.Dialogue)return current;
        var saved=(Appearance??new()).Validate();
        var active=current.Appearance??ReadingArea.DefaultAppearance(ReadingAreaKind.Dialogue);
        return current with{
            FontSize=Math.Clamp(FontSize,14,48),Background=Math.Clamp(Background,0,100),
            Appearance=active with{
                Font=saved.Font,Backdrop=saved.Backdrop,Align=saved.Align,Vertical=saved.Vertical,Position=saved.Position,
                MatchSize=saved.MatchSize,SpeakerColors=saved.SpeakerColors,SpeakerColor=saved.SpeakerColor,
                Outline=saved.Outline,FadeMs=saved.FadeMs,Accent=saved.Accent,CoverMinimum=saved.CoverMinimum,
                AccentOpacity=saved.AccentOpacity,AccentStrength=saved.AccentStrength,BoldLabels=saved.BoldLabels
            }
        };
    }
}

/// <summary>The original is captured once. Saving a look never edits the other slot.</summary>
public sealed record DialogueStyleSlots(DialogueStyleSnapshot? Original=null,DialogueStyleSnapshot? Saved=null)
{
    public DialogueStyleSlots KeepOriginal(DialogueStyleSnapshot candidate) =>
        Original is null?this with{Original=candidate}:this;

    public DialogueStyleSlots SaveLook(DialogueStyleSnapshot look)=>this with{Saved=look};
}
