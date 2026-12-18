// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core.Tests;

public sealed class UiRowRecoveryTests
{
    private static TextLine Prompt(string text,string button,double y,double gx=.91)
    {
        var title=new TextBox(.66,y,gx-.02,y+.033);
        var glyph=new TextBox(gx,y,gx+.023,y+.033);
        return new(text+" "+button,title.Union(glyph),Words:[new(text,title),new(button,glyph)]);
    }

    [Theory]
    [InlineData("REMINDERS")]
    [InlineData("VIEW ALBUM")]
    [InlineData("QUICK ACTIONS")]
    public void RecoversUnknownLabelOnlyNextToCorroboratingControls(string text)
    {
        var unknown=Prompt(text,"X",.80);
        var primary=new Reading([Prompt("SELECT","A",.85),Prompt("EXIT","B",.90)]);
        var secondary=new Reading([unknown,Prompt("SELEGT","A",.85)]);
        var merged=UiRowRecovery.Merge(primary,secondary,ReadingAreaKind.Controls);
        var recovered=ControlPrompts.SpatialLabels(merged,900,500);
        Assert.Equal(new[]{text,"SELECT","EXIT"},recovered.Lines.Select(l=>l.Text));
        Assert.Equal(unknown.Words![0].Box, recovered.Lines[0].Box);
        Assert.Empty(ControlPrompts.SpatialLabels(new([unknown]),900,500).Lines);
        Assert.DoesNotContain(ControlPrompts.SpatialLabels(new([Prompt(text,"X",.80,.54),..primary.Lines]),900,500).Lines,l=>l.Text==text);
    }

    [Fact]
    public void ComplementsMenuRowsWithoutReplacingPrimaryOrReusingChangedPixels()
    {
        var menu=new TextLine("Settings",new(.09,.38,.22,.42));
        var photo=new TextLine("Photo Studio",new(.09,.30,.22,.35));
        var supplemental=new Reading([photo,menu with{Text="Settingz"}]);
        var merged=UiRowRecovery.Merge(new([menu]),supplemental,ReadingAreaKind.Menu);
        Assert.Equal(new[]{"Photo Studio","Settings"},merged.Lines.Select(l=>l.Text));

        var original=Frame.Blank(300,180);var current=Frame.Blank(300,180);
        current.Pixels[58*current.Stride+40*4]=255;
        var carry=UiRowRecovery.UnchangedRows(original,current,supplemental);
        Assert.Equal("Settingz",Assert.Single(carry.Lines).Text);
    }

    [Fact]
    public void MergesAMissingGlyphWithoutChangingPrimaryWords()
    {
        var full=Prompt("REMINDERS","X",.8);
        var word=full.Words![0];
        var merged=UiRowRecovery.Merge(new([new(word.Text,word.Box,Words:[word])]),new([full]),ReadingAreaKind.Controls);
        Assert.Equal(full.Text,Assert.Single(merged.Lines).Text);
    }
}
