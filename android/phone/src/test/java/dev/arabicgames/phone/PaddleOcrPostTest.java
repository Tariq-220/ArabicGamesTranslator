package dev.arabicgames.phone;

import java.nio.FloatBuffer;
import java.util.List;
import org.junit.Test;
import static org.junit.Assert.*;

public class PaddleOcrPostTest {
    @Test public void decodesRepeatedLettersAcrossCtcBlanksAndTracksWords() {
        int[] sequence = {0,1,1,0,1,3,3,2,2,0};
        float[] probabilities = new float[sequence.length * 4];
        for (int i=0; i<sequence.length; i++) probabilities[i*4+sequence[i]]=.9f;
        var decoded = PaddleOcrPost.decode(FloatBuffer.wrap(probabilities), sequence.length, 4,
                List.of("l","a"," "));
        assertEquals("ll a", decoded.text());
        assertEquals(List.of(new PaddleOcrPost.Token("ll",1,5), new PaddleOcrPost.Token("a",7,9)),
                decoded.words());
        assertEquals(.9f, decoded.confidence(), .001f);
    }

    @Test public void expandsDetectedTextAndIgnoresAnIsolatedHotPixel() {
        float[] heatmap = new float[20 * 20];
        for (int y=6; y<10; y++) for (int x=5; x<13; x++) heatmap[y*20+x]=.8f;
        heatmap[19]=.9f;
        var boxes = PaddleOcrPost.boxes(FloatBuffer.wrap(heatmap),20,20);
        assertEquals(1,boxes.size());
        assertEquals(3,boxes.get(0).left());
        assertEquals(4,boxes.get(0).top());
        assertEquals(15,boxes.get(0).right());
        assertEquals(12,boxes.get(0).bottom());
    }
}
