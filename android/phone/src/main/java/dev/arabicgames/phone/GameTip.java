// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.graphics.RectF;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.Locale;
import org.json.JSONObject;

/** Detects a narrow instruction panel and keeps its translated display adjacent to it. */
final class GameTip {
    static PhoneAreas.Row select(List<PhoneAreas.Row> input) {
        List<PhoneAreas.Row> lines = new ArrayList<>();
        for (PhoneAreas.Row row : input) {
            if (MapCardPolicy.dark(row) && row.foreground.equals("#FFFFFF")
                    && row.source.matches(".*[A-Za-z].*") && !PhoneAreas.dialogue(row.source)) {
                lines.add(row);
            }
        }
        lines.sort(Comparator.comparingDouble(row -> row.box.top));
        for (int first = 0; first < lines.size(); first++) {
            var anchor = lines.get(first);
            RectF bounds = new RectF(anchor.box);
            PhoneAreas.Row previous = anchor;
            StringBuilder words = new StringBuilder(anchor.source);
            int count = 1;
            for (int i = first + 1; i < lines.size() && count < 5; i++) {
                var line = lines.get(i);
                float height = Math.max(line.box.height(), previous.box.height());
                if (line.box.top - previous.box.bottom > height * 1.15f) break;
                if (line.box.centerY() <= previous.box.centerY()
                        || Math.abs(line.box.left - anchor.box.left) > .085
                        || !line.background.substring(0, 3).equals(anchor.background.substring(0, 3))) continue;
                words.append(' ').append(line.source);
                bounds.union(line.box);
                previous = line;
                count++;
            }
            String text = words.toString();
            if ((count >= 2 && text.length() >= 26 || known(text) != null)
                    && bounds.width() > .15 && bounds.height() < .64 && text.length() <= 300) {
                return new PhoneAreas.Row(text, bounds, anchor.background, anchor.foreground, false);
            }
        }
        return null;
    }

    static String known(String source) {
        String key = source.toLowerCase(Locale.ROOT).replaceAll("[^a-z]+", " ").trim();
        if (key.equals("missing will impact your score use combat focus to highlight targets and line up your shot"))
            return "سيؤثر إخفاقك في إصابة الهدف على نتيجتك. استخدم التركيز القتالي لإبراز الأهداف وتسديد طلقاتك.";
        return null;
    }

    static double top(double sourceTop, double sourceBottom, double height, double gap, boolean above) {
        double preferred = above ? sourceTop - gap - height : sourceBottom + gap;
        if (preferred >= 0 && preferred + height <= 1) return preferred;
        double other = above ? sourceBottom + gap : sourceTop - gap - height;
        if (other >= 0 && other + height <= 1) return other;
        return -1;
    }

    static boolean above(JSONObject card) { return "above".equals(card.optString("tipPlacement")); }
}
