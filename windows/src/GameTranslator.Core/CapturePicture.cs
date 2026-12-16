// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;

/// <summary>Relates a window capture with black bars to the HDMI game's 16:9 picture.</summary>
public static class CapturePicture
{
    public static TextBox? Find(Frame frame)
    {
        if(frame.Width<320||frame.Height<180)return null;
        double ratio=frame.Width/(double)frame.Height;
        if(Math.Abs(ratio-16d/9)<.045)return null;

        int width=frame.Width,height=frame.Height;
        int expectedWidth=(int)Math.Round(height*16d/9),expectedHeight=(int)Math.Round(width*9d/16);
        bool vertical=ratio<16d/9;
        int excess=vertical?height-expectedHeight:width-expectedWidth;
        int length=vertical?height:width;
        if(excess<12||excess>length*.36)return null;
        bool DarkLine(int i)
        {
            int dark=0;
            for(int j=1;j<=24;j++){
                int x=vertical?j*width/25:i;
                int y=vertical?i:j*height/25;
                int p=y*frame.Stride+x*4;
                if(Math.Max(frame.Pixels[p],Math.Max(frame.Pixels[p+1],frame.Pixels[p+2]))<=17)dark++;
            }
            return dark>=23;
        }
        int leading=0,trailing=0;
        while(leading<=excess+4&&DarkLine(leading))leading+=2;
        while(trailing<=excess+4&&DarkLine(length-1-trailing))trailing+=2;
        if(Math.Abs(leading+trailing-excess)>Math.Max(6,length*.012))return null;
        // Check two interior rows so a nearly black loading scene cannot imply an inset.
        int first=leading+(length-leading-trailing)/4,last=length-1-trailing-(length-leading-trailing)/4;
        if(DarkLine(first)&&DarkLine(last))return null;
        return vertical?new(0,leading/(double)height,1,1-trailing/(double)height)
                       :new(leading/(double)width,0,1-trailing/(double)width,1);
    }

    public static AreaCaption Project(AreaCaption caption,TextBox picture)
    {
        if(caption.Clear)return caption;
        double X(double x)=>(x-picture.Left)/(picture.Right-picture.Left);
        double Y(double y)=>(y-picture.Top)/(picture.Bottom-picture.Top);
        var box=caption.Output;
        if(box is {Left:0,Right:1,Top:0,Bottom:1}&&caption.Panel is {Image:null,Kind:"map"} panel)
        {
            var cells=panel.Cells.Select(cell=>cell with{Box=new(X(cell.Box.Left),Y(cell.Box.Top),X(cell.Box.Right),Y(cell.Box.Bottom)),
                LineHeight=cell.LineHeight/(picture.Bottom-picture.Top)})
                .Where(cell=>cell.Box.Left>=0&&cell.Box.Right<=1&&cell.Box.Top>=0&&cell.Box.Bottom<=1).ToArray();
            if(cells.Length==0)return caption with{Clear=true};
            return caption with{Panel=panel with{Width=Math.Max(1,(int)(panel.Width*(picture.Right-picture.Left))),
                Height=Math.Max(1,(int)(panel.Height*(picture.Bottom-picture.Top))),Cells=cells}};
        }
        if(box.Left<picture.Left-.005||box.Right>picture.Right+.005||box.Top<picture.Top-.005||box.Bottom>picture.Bottom+.005)
            return caption;
        return caption with{Output=new(Math.Clamp(Y(box.Top),0,1),Math.Clamp(Y(box.Bottom),0,1),
            Math.Clamp(X(box.Left),0,1),Math.Clamp(X(box.Right),0,1))};
    }
}
