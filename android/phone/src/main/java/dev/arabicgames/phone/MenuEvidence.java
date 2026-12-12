// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.graphics.RectF;
import java.util.ArrayList;
import java.util.List;
import java.util.function.Function;
import java.util.regex.Pattern;

/** The supported layouts require matching UI anchors in their screen positions. */
final class MenuEvidence {
    private static final Pattern PAUSE_ITEM = Pattern.compile(
            "(?:map|game|store|help|photo studio|settings)", Pattern.CASE_INSENSITIVE);
    private static final Pattern MAP_TAB = Pattern.compile(
            "(?:map|brief|progress|jason [&+] lucia)", Pattern.CASE_INSENSITIVE);
    private static final Pattern STORY_HEADER = Pattern.compile("(?:story|optional)", Pattern.CASE_INSENSITIVE);

    static List<PhoneAreas.Row> select(List<PhoneAreas.Row> input, Function<PhoneAreas.Row, RectF> screenBox) {
        List<PhoneAreas.Row> sidebar = new ArrayList<>();
        List<PhoneAreas.Row> tabs = new ArrayList<>();
        List<PhoneAreas.Row> story = new ArrayList<>();
        for (PhoneAreas.Row row : input) {
            RectF box = screenBox.apply(row);
            String text = canonical(row.source);
            if (!text.equals(row.source.trim())) row.source = text;
            if (box.centerX() < .30f && box.centerY() >= .18f && box.centerY() < .77f
                    && PAUSE_ITEM.matcher(text).matches()) sidebar.add(row);
            if (box.centerY() < .13f && MAP_TAB.matcher(text).matches()) tabs.add(row);
            if (box.left < .30f && box.right < .37f && box.centerY() >= .035f && box.centerY() < .72f
                    && row.source.split("\\s+").length <= 8) story.add(row);
        }
        long uniqueSidebar = sidebar.stream().map(row -> row.source.trim().toLowerCase(java.util.Locale.ROOT))
                .distinct().count();
        if (uniqueSidebar >= 3 && aligned(sidebar, screenBox)) return sidebar;
        long uniqueTabs = tabs.stream().map(row -> row.source.trim().toLowerCase(java.util.Locale.ROOT))
                .distinct().count();
        long storyHeaders = story.stream().map(row -> row.source.trim().toLowerCase(java.util.Locale.ROOT))
                .filter(text -> STORY_HEADER.matcher(text).matches()).distinct().count();
        if (storyHeaders >= 2 && story.size() >= 4) {
            tabs.addAll(story);
            return tabs;
        }
        if (uniqueTabs < 2) return List.of();
        if (storyHeaders > 0) {
            tabs.addAll(story);
        }
        return tabs;
    }

    static String canonical(String text) {
        String value=text.trim();
        return switch(value.toLowerCase(java.util.Locale.ROOT)) {
            case "photo studi", "photo studic" -> "Photo Studio";
            case "20 view", "2dview" -> "2D View";
            case "selec", "selei" -> "Select";
            case "bick" -> "Back";
            case "setting", "setting s" -> "Settings";
            case "progres" -> "Progress";
            case "set destinatio" -> "Set Destination";
            default -> value;
        };
    }

    private static boolean aligned(List<PhoneAreas.Row> rows, Function<PhoneAreas.Row, RectF> screenBox) {
        double min = rows.stream().mapToDouble(row -> screenBox.apply(row).left).min().orElse(0);
        double max = rows.stream().mapToDouble(row -> screenBox.apply(row).left).max().orElse(1);
        return max - min <= .065;
    }
}
