// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import ai.onnxruntime.OnnxTensor;
import ai.onnxruntime.OrtEnvironment;
import ai.onnxruntime.OrtSession;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Point;
import android.graphics.Rect;
import com.google.mlkit.vision.text.Text;
import java.io.BufferedReader;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.FloatBuffer;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** Runs the English PP-OCRv4 mobile detection and recognition models on the phone. */
final class PaddleTextReader {
    private static final int DET_LIMIT = 640;
    private static final int REC_HEIGHT = 48;
    private static final int REC_LIMIT = 512;
    private static final float[] DET_MEAN = {.485f, .456f, .406f};
    private static final float[] DET_STD = {.229f, .224f, .225f};
    private final OrtEnvironment environment;
    private final OrtSession detection;
    private final OrtSession recognition;
    private final List<String> dictionary = new ArrayList<>();

    PaddleTextReader(Context context) throws Exception {
        try (var words = new BufferedReader(new InputStreamReader(
                context.getAssets().open("paddle-ocr/english.txt"), StandardCharsets.UTF_8))) {
            for (String line; (line = words.readLine()) != null;) dictionary.add(line);
        }
        dictionary.add(" "); // Paddle appends a space token after the published dictionary.
        environment = OrtEnvironment.getEnvironment();
        detection = open(context, "detection.onnx");
        try {
            recognition = open(context, "english.onnx");
        } catch (Exception failure) {
            detection.close();
            throw failure;
        }
    }

    private OrtSession open(Context context, String name) throws Exception {
        try (InputStream input = context.getAssets().open("paddle-ocr/" + name);
             var options = new OrtSession.SessionOptions()) {
            options.setIntraOpNumThreads(1);
            options.setInterOpNumThreads(1);
            var bytes = new java.io.ByteArrayOutputStream();
            byte[] buffer = new byte[32 * 1024];
            for (int read; (read = input.read(buffer)) != -1;) bytes.write(buffer, 0, read);
            return environment.createSession(bytes.toByteArray(), options);
        }
    }

    Text read(Bitmap input,java.util.function.BooleanSupplier cancelled) throws Exception {
        if(cancelled.getAsBoolean())return new Text("",List.of());
        int width = input.getWidth(), height = input.getHeight();
        if (width < 2 || height < 2) return new Text("", List.of());
        float scale = Math.min(DET_LIMIT / (float) Math.max(width, height), Math.max(1, 64f / Math.min(width, height)));
        int dw = rounded32(width * scale), dh = rounded32(height * scale);
        List<PaddleOcrPost.Box> boxes;
        try (var tensor = tensor(input, dw, dh, dw, true);
             var result = detection.run(Collections.singletonMap(detection.getInputNames().iterator().next(), tensor))) {
            OnnxTensor map = (OnnxTensor) result.get(0);
            long[] shape = map.getInfo().getShape();
            dw = (int) shape[3];
            dh = (int) shape[2];
            boxes = PaddleOcrPost.boxes(map.getFloatBuffer(), dw, dh);
        }
        List<Text.TextBlock> blocks = new ArrayList<>();
        StringBuilder full = new StringBuilder();
        for (PaddleOcrPost.Box box : boxes) {
            if(cancelled.getAsBoolean())break;
            Rect source = new Rect(box.left() * width / dw, box.top() * height / dh,
                    Math.min(width, (int) Math.ceil(box.right() * (double) width / dw)),
                    Math.min(height, (int) Math.ceil(box.bottom() * (double) height / dh)));
            if (source.width() < 3 || source.height() < 2) continue;
            Bitmap crop = Bitmap.createBitmap(input, source.left, source.top, source.width(), source.height());
            try {
                Text.TextBlock block = readLine(crop, source);
                if (block == null) continue;
                if (full.length() > 0) full.append('\n');
                full.append(block.getText());
                blocks.add(block);
            } finally {
                if (crop != input) crop.recycle();
            }
        }
        return new Text(full.toString(), blocks);
    }

    private Text.TextBlock readLine(Bitmap crop, Rect source) throws Exception {
        int scaled = Math.min(REC_LIMIT, Math.max(10, Math.round(REC_HEIGHT * crop.getWidth() / (float) crop.getHeight())));
        int padded = Math.max(96, ((scaled + 31) / 32) * 32);
        try (var tensor = tensor(crop, scaled, REC_HEIGHT, padded, false);
             var result = recognition.run(Collections.singletonMap(recognition.getInputNames().iterator().next(), tensor))) {
            OnnxTensor output = (OnnxTensor) result.get(0);
            long[] shape = output.getInfo().getShape();
            int steps = (int) shape[1];
            PaddleOcrPost.Decoded decoded = PaddleOcrPost.decode(output.getFloatBuffer(), steps, (int) shape[2], dictionary);
            if (decoded.text().isEmpty() || decoded.confidence() < .52f) return null;
            List<Text.Element> elements = new ArrayList<>();
            for (PaddleOcrPost.Token word : decoded.words()) {
                float pixelPerStep = source.width() * padded / (float)(steps * scaled);
                int left = Math.min(source.right - 1, source.left + (int)(word.start() * pixelPerStep));
                int right = Math.max(left + 1, Math.min(source.right, source.left + (int)Math.ceil(word.end() * pixelPerStep)));
                Rect bound = new Rect(left, source.top, right, source.bottom);
                elements.add(new Text.Element(word.value(), bound, corners(bound), "en", null, decoded.confidence(), 0, List.of()));
            }
            var line = new Text.Line(decoded.text(), source, corners(source), "en", null, elements, decoded.confidence(), 0);
            return new Text.TextBlock(decoded.text(), source, corners(source), "en", null, List.of(line));
        }
    }

    private static List<Point> corners(Rect box) {
        return List.of(new Point(box.left,box.top), new Point(box.right,box.top),
                new Point(box.right,box.bottom), new Point(box.left,box.bottom));
    }

    private static int rounded32(float size) { return Math.max(32, 32 * Math.round(size / 32)); }

    private OnnxTensor tensor(Bitmap source, int width, int height, int canvasWidth, boolean detect) throws Exception {
        Bitmap resized = Bitmap.createScaledBitmap(source, width, height, true);
        int[] pixels = new int[width * height];
        try {
            resized.getPixels(pixels, 0, width, 0, 0, width, height);
        } finally {
            if (resized != source) resized.recycle();
        }
        int plane = canvasWidth * height;
        float[] tensor = new float[plane * 3];
        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                int pixel = pixels[y * width + x], at = y * canvasWidth + x;
                for (int channel = 0; channel < 3; channel++) {
                    float value = (pixel >>> (8 * channel) & 255) / 255f;
                    tensor[at + plane * channel] = detect ? (value - DET_MEAN[channel]) / DET_STD[channel] : value * 2 - 1;
                }
            }
        }
        return OnnxTensor.createTensor(environment, FloatBuffer.wrap(tensor), new long[]{1,3,height,canvasWidth});
    }
}
