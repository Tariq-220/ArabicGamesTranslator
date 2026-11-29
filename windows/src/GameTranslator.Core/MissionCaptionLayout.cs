// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>An objective is one caption in the user's output box, not a shrinking OCR ink cell.</summary>
public static class MissionCaptionLayout
{
    public static (CropRegion Output,PanelLayout Panel) Arrange(ReadingArea area,string source,string text,int screenWidth,int screenHeight)
    {
        screenWidth=Math.Max(1,screenWidth);screenHeight=Math.Max(1,screenHeight);
        text=string.Join(' ',text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
        var output=area.PresentationOutput();var font=area.FontSize*screenWidth/1920d;
        // Objectives are a one-line strip. A narrow edited box must grow sideways, not
        // become a column covering the original objective or the main dialogue.
        var width=Math.Max(1,(int)Math.Ceiling(Math.Min(screenWidth*.96,Math.Max((output.Right-output.Left)*screenWidth,text.Length*font*.8+font*1.3))));
        var height=Math.Min(screenHeight,Math.Max(1,(int)Math.Ceiling(font*1.85)));
        var left=Math.Clamp((output.Left+output.Right-width/(double)screenWidth)/2,0,1-width/(double)screenWidth);
        var top=Math.Clamp(output.Top,0,Math.Max(0,1-height/(double)screenHeight));
        // Only the explicit automatic placement follows the source. A manual edit
        // must remain usable even when the reading box also includes dialogue.
        if(area.Appearance?.Position=="above"&&top+height/(double)screenHeight>area.Source.Top-.006)top=Math.Max(0,area.Source.Top-height/(double)screenHeight-.006);
        output=new(top,top+height/(double)screenHeight,left,left+width/(double)screenWidth);
        var cell=new PanelCell(source,text,new(0,0,1,1),"#16243E","#FFFFFF",font/height);
        return (output,new(width,height,"objective",null,[cell]));
    }
}
