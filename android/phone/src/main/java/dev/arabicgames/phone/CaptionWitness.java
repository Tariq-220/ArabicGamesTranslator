// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.graphics.Bitmap;
import android.graphics.RectF;

/** Small luminance samples from recognized text, checked between OCR results. */
final class CaptionWitness {
    private static final int COLUMNS=12, ROWS=5;
    final RectF screen;
    private final int[] pixels;

    private CaptionWitness(RectF screen,int[] pixels){
        this.screen=new RectF(screen);
        this.pixels=pixels;
    }

    static CaptionWitness from(Bitmap crop,RectF local,RectF screen){
        if(local.width()*crop.getWidth()<26||local.height()*crop.getHeight()<8)return null;
        int[] pixels=read(crop,local);
        int low=255,high=0;
        for(int p:pixels){low=Math.min(low,p);high=Math.max(high,p);}
        return high-low<65?null:new CaptionWitness(screen,pixels);
    }

    boolean changed(Bitmap frame){
        int[] current=read(frame,screen);
        return changed(pixels,current);
    }

    static boolean changed(int[] old,int[] current){
        int difference=0,strong=0;
        for(int i=0;i<old.length;i++){
            int delta=Math.abs(old[i]-current[i]);
            difference+=delta;
            if(delta>=58)strong++;
        }
        return difference>=old.length*31&&strong*4>=old.length;
    }

    private static int[] read(Bitmap image,RectF box){
        int[] result=new int[COLUMNS*ROWS];
        for(int y=0;y<ROWS;y++){
            int py=Math.max(0,Math.min(image.getHeight()-1,(int)((box.top+(y+.5f)*box.height()/ROWS)*image.getHeight())));
            for(int x=0;x<COLUMNS;x++){
                int px=Math.max(0,Math.min(image.getWidth()-1,(int)((box.left+(x+.5f)*box.width()/COLUMNS)*image.getWidth())));
                int rgb=image.getPixel(px,py);
                result[y*COLUMNS+x]=(((rgb>>16)&255)*3+((rgb>>8)&255)*6+(rgb&255))/10;
            }
        }
        return result;
    }
}
