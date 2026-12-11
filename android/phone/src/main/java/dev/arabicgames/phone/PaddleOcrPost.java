// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import java.nio.FloatBuffer;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;

/** Bounded decoding for the PP-OCR mobile detector and English CTC recognizer. */
final class PaddleOcrPost {
    record Box(int left, int top, int right, int bottom, float score) {}
    record Token(String value, int start, int end) {}
    record Decoded(String text, List<Token> words, float confidence) {}

    static List<Box> boxes(FloatBuffer scores, int width, int height) {
        int length = width * height;
        boolean[] visited = new boolean[length];
        int[] pending = new int[length];
        List<Box> found = new ArrayList<>();
        for (int start = 0; start < length; start++) {
            if (visited[start] || scores.get(start) < .30f) continue;
            visited[start] = true;
            pending[0] = start;
            int size = 1;
            int left = width, top = height, right = 0, bottom = 0;
            float sum = 0;
            for (int at = 0; at < size; at++) {
                int index = pending[at], x = index % width, y = index / width;
                left = Math.min(left, x);
                top = Math.min(top, y);
                right = Math.max(right, x + 1);
                bottom = Math.max(bottom, y + 1);
                sum += scores.get(index);
                if (x > 0) size = visit(scores, visited, pending, size, index - 1);
                if (x + 1 < width) size = visit(scores, visited, pending, size, index + 1);
                if (y > 0) size = visit(scores, visited, pending, size, index - width);
                if (y + 1 < height) size = visit(scores, visited, pending, size, index + width);
            }
            float score = sum / size;
            int boxHeight = bottom - top, boxWidth = right - left;
            if (boxHeight < 3 || boxWidth < 4 || size < 12 || score < .48f) continue;
            if (boxWidth > width * .98f && boxHeight > height * .80f) continue;
            int pad = Math.max(2, (int) (Math.min(boxHeight, boxWidth) * .38f));
            found.add(new Box(Math.max(0, left - pad), Math.max(0, top - pad),
                    Math.min(width, right + pad), Math.min(height, bottom + pad), score));
        }
        found.sort(Comparator.comparingDouble(Box::score).reversed());
        if (found.size() > 48) found = new ArrayList<>(found.subList(0, 48));
        found.sort(Comparator.comparingInt(Box::top).thenComparingInt(Box::left));
        return found;
    }

    private static int visit(FloatBuffer scores, boolean[] visited, int[] pending, int size, int index) {
        if (!visited[index] && scores.get(index) >= .30f) {
            visited[index] = true;
            pending[size++] = index;
        }
        return size;
    }

    static Decoded decode(FloatBuffer scores, int steps, int classes, List<String> dictionary) {
        if (classes != dictionary.size() + 1) throw new IllegalArgumentException("OCR dictionary size");
        StringBuilder word = new StringBuilder(), text = new StringBuilder();
        List<Token> words = new ArrayList<>();
        int previous = -1, first = 0, end = 0, count = 0;
        float sum = 0;
        for (int t = 0; t < steps; t++) {
            int offset = t * classes, best = 0;
            for (int i = 1; i < classes; i++) if (scores.get(offset+i) > scores.get(offset+best)) best = i;
            if (best == previous && best != 0 && word.length() > 0) end = t + 1;
            if (best != 0 && best != previous) {
                String letter = dictionary.get(best - 1);
                if (" ".equals(letter)) {
                    addWord(words, text, word, first, end);
                } else {
                    if (word.length() == 0) first = t;
                    word.append(letter);
                    end = t + 1;
                    sum += scores.get(offset + best);
                    count++;
                }
            }
            previous = best;
        }
        addWord(words, text, word, first, end);
        return new Decoded(text.toString(), words, count == 0 ? 0 : sum / count);
    }

    private static void addWord(List<Token> words, StringBuilder text, StringBuilder word, int first, int end) {
        if (word.length() == 0) return;
        if (text.length() > 0) text.append(' ');
        text.append(word);
        words.add(new Token(word.toString(), first, end));
        word.setLength(0);
    }
}
