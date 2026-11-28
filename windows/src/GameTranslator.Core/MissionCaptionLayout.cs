// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>An objective is one caption in the user's output box, not a shrinking OCR ink cell.</summary>
public static class MissionCaptionLayout
{
    public static (CropRegion Output,PanelLayout Panel) Arrange(ReadingArea area,string source,string text,int screenWidth,int screenHeight)
    {
        screenWidth=Math.Max(1,screenWidth);screenHeight=Math.Max(1,screenHeight);
        var output=area.PresentationOutput();var width=Math.Max(1,(int)Math.Round((output.Right-output.Left)*screenWidth));
        var font=area.FontSize*screenWidth/1920d;var available=Math.Max(font,width-font*1.2);
        int rows=0;foreach(var line in text.Split('\n')){
            double used=0;rows++;
            foreach(var word in line.Split(' ',StringSplitOptions.RemoveEmptyEntries)){
                var length=word.Length*font*.7; // Reserve room for Arabic shaping and client padding.
                if(used>0&&used+length>available){rows++;used=0;}
                if(length>available){rows+=(int)(length/available);length%=available;}
                used+=length+font*.35;
            }
        }
        var height=Math.Min(screenHeight,Math.Max((int)Math.Ceiling((output.Bottom-output.Top)*screenHeight),(int)Math.Ceiling(rows*font*1.8+font*.65)));
        var top=Math.Min(output.Top,Math.Max(0,1-height/(double)screenHeight));
        output=output with{Top=top,Bottom=top+height/(double)screenHeight};
        var cell=new PanelCell(source,text,new(0,0,1,1),"#16243E","#FFFFFF",font/height);
        return (output,new(width,height,"spatial",null,[cell]));
    }
}
