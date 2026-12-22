// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;

namespace GameTranslator.Core.Tests;

public sealed class WindowsRobberyMenuRegressionTests
{
    [Fact]
    public void RobberyListKeepsBothSectionsAndSelectedRowButNotDescriptionOrMapLabels()
    {
        var selected = new TextLine("Randy's Wish List",new(.057,.31,.23,.344));
        var reading = new Reading([
            new("MAP",new(.35,.025,.40,.055)),
            new("ROBBERIES",new(.015,.10,.12,.139)),
            new("Speak to Yasmani for Work",new(.057,.18,.27,.212)),
            selected,
            new("TARGETS",new(.027,.49,.13,.522)),
            new("Bank Jobs",new(.057,.57,.159,.606)),
            new("Stick Ups",new(.057,.83,.15,.865)),
            new("RANDY'S WISH LIST",new(.62,.37,.89,.403)),
            new("Randy Kozlov provided a list of high-end cars.",new(.60,.42,.94,.456)),
            new("Little York Village",new(.38,.55,.54,.581)),
            new("SET DESTINATION",new(.79,.84,.92,.886)),
            new("3 / 19",new(.026,.934,.079,.963))
        ]);
        var frame = Frame.Blank(480,270);
        Array.Fill(frame.Pixels,(byte)235); // Selected text can be on a pale strip.
        foreach(bool includeDescription in new[]{true,false})
        {
            var result=MenuReading.Select(frame,reading,includeDescription);
            Assert.Equal(["MAP","ROBBERIES","Speak to Yasmani for Work","Randy's Wish List","TARGETS","Bank Jobs","Stick Ups"],
                result.Lines.Select(l=>l.Text));
            Assert.Contains(selected,result.Lines);
        }
    }

    [Fact]
    public void RobberyHeaderWithClippedLeftEdgeNeedsCorroborationAndKeepsRealRows()
    {
        var clipped = new TextLine("BBERIES",new(.0,.09,.09,.115));
        var targets = new TextLine("TARGETS",new(.025,.43,.13,.46));
        var bank = new TextLine("Bank Jobs",new(.055,.56,.15,.59));
        var frame = Frame.Blank(480,270);
        Assert.Equal(["ROBBERIES","TARGETS","Bank Jobs"],MenuReading.Select(frame,new([clipped,targets,bank])).Lines.Select(l=>l.Text));
        Assert.Empty(MenuReading.Select(frame,new([clipped,bank])).Lines);
    }

    [Fact]
    public void WordsFromOneOcrLineStayInTheirOwnPane()
    {
        var words = new TextWord[]{
            new("◇",new(.032,.40,.047,.43)),
            new("Bank",new(.053,.40,.10,.43)),
            new("Jobs",new(.109,.40,.149,.43)),
            new("›",new(.17,.40,.179,.43)),
            new("Moses",new(.61,.40,.69,.43)),
        };
        var reading = new Reading([
            new("ROBBERIES",new(.02,.10,.14,.132)),
            new("◇ Bank Jobs › Moses",new(.032,.40,.69,.43),Words:words),
            new("Jason: We need to leave.",new(.02,.68,.22,.71))
        ]);
        var frame=Frame.Blank(480,270);
        var selected=MenuReading.Select(frame,reading);
        Assert.Equal(["ROBBERIES","Bank Jobs"],selected.Lines.Select(l=>l.Text));
        Assert.Equal(new TextBox(.053,.40,.149,.43),selected.Lines[1].Box!.Value);
        Assert.Equal(["Bank","Jobs"],selected.Lines[1].Words!.Select(w=>w.Text));
        Assert.Contains(SpatialLabelLayout.Build(frame,selected,reading,new(0,0,1,1),480,270,true,kind:ReadingAreaKind.Menu).Cells,
            c=>c.Source=="Bank Jobs");
    }

    [Fact]
    public void PlatformChromeAndFooterDoNotGetSentAsPauseMenuText()
    {
        var reading = new Reading([
            new("Xbox",new(.02,.012,.12,.05)),
            new("ArabicGames",new(.14,.012,.26,.05)),
            new("SETTINGS",new(.36,.06,.49,.091)),
            new("O Help",new(.56,.06,.64,.095),Words:[new("O",new(.56,.06,.576,.095)),new("Help",new(.59,.06,.64,.095))]),
            new("Audio",new(.05,.29,.25,.34)),
            new("PHOTO STUDIO O SELECT O BACK O",new(.59,.91,.99,.943))
        ]);
        var result=MenuReading.Select(Frame.Blank(480,270),reading);
        Assert.Equal(["SETTINGS","Help","Audio"],result.Lines.Select(l=>l.Text));
        Assert.Equal(.59,result.Lines[1].Box!.Value.Left);
    }
}
