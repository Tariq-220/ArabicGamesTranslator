// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.content.Context;
import android.graphics.RectF;
import android.view.View;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.LinearLayout;
import android.widget.Spinner;
import java.util.List;
import org.json.JSONException;
import org.json.JSONObject;

final class LabelPlacement {
    static boolean applies(String kind) {
        return "menu".equals(kind) || "controls".equals(kind);
    }

    static boolean overlay(JSONObject card) {
        return "overlay".equals(card.optString("labelPlacement"));
    }

    static boolean horizontalControls(List<RectF> sources, float frameHeight) {
        int aligned = 0;
        for (RectF source : sources) {
            if (source.centerY() < frameHeight * .78f) continue;
            int count = 0;
            for (RectF other : sources) {
                if (Math.abs(source.centerY() - other.centerY()) <= Math.max(source.height(), other.height()) * .7f)
                    count++;
            }
            aligned = Math.max(aligned, count);
        }
        return aligned >= 2 && aligned * 2 > sources.size();
    }

    static float horizontalSlot(RectF source, List<RectF> sources, float frameWidth) {
        float width = frameWidth;
        for (RectF other : sources) {
            if (source == other || Math.abs(source.centerY()-other.centerY()) > Math.max(source.height(),other.height())) continue;
            width = Math.min(width, Math.abs(other.centerX()-source.centerX())-4);
        }
        return Math.max(0,width);
    }

    // All inputs are pixel coordinates in the original frame.
    static RectF fit(RectF source, float width, float height, float frameWidth, float frameHeight,
                     boolean overlay, String side, List<RectF> obstacles) {
        if (height > frameHeight || width > frameWidth) return null;
        float top = Math.max(0, Math.min(frameHeight - height, source.centerY() - height / 2));
        float gap = Math.max(3, source.height() * .23f);
        if ("above".equals(side)||"below".equals(side)) {
            float adjacent = "above".equals(side)?source.top-gap-height:source.bottom+gap;
            if (adjacent < 0||adjacent+height>frameHeight) return null;
            float centered = Math.max(0, Math.min(frameWidth - width, source.centerX() - width / 2));
            return available(centered, adjacent, width, height, frameWidth, obstacles, null);
        }
        float left = source.left - gap - width, right = source.right + gap;
        if (overlay) {
            float min = 0, max = frameWidth;
            for (RectF obstacle : obstacles) {
                if (obstacle == source || obstacle.bottom <= top || obstacle.top >= top + height) continue;
                if (obstacle.right <= source.left) min = Math.max(min, obstacle.right);
                if (obstacle.left >= source.right) max = Math.min(max, obstacle.left);
            }
            if (max - min < width) return null;
            return available(Math.max(min, Math.min(max - width, source.centerX() - width / 2)),
                    top, width, height, frameWidth, obstacles, source);
        }
        RectF onLeft = available(left, top, width, height, frameWidth, obstacles, null);
        RectF onRight = available(right, top, width, height, frameWidth, obstacles, null);
        if ("left".equals(side)) return onLeft != null ? onLeft : onRight;
        if ("right".equals(side)) return onRight != null ? onRight : onLeft;
        return onRight == null || onLeft != null && source.left > frameWidth - source.right
                ? onLeft : onRight;
    }

    private static RectF available(float left, float top, float width, float height, float frameWidth,
                                   List<RectF> obstacles, RectF ignored) {
        if (left < 0 || left + width > frameWidth) return null;
        RectF box = new RectF(left, top, left + width, top + height);
        for (RectF obstacle : obstacles) {
            if (obstacle != ignored && RectF.intersects(box, obstacle)) return null;
        }
        return box;
    }

    static void picker(Context context, LinearLayout parent, JSONObject card, Runnable save) {
        if("menu".equals(card.optString("kind")))
            choice(context, parent, card, save, "موضع الترجمة", "labelPlacement",
                    new String[]{"beside", "overlay", "above"},
                    new String[]{"بجانب النص · دون خلفية", "تغطية النص · بلون الخلفية", "أعلى النص · دون تغطيته"});
        else
            choice(context, parent, card, save, "موضع الترجمة", "labelPlacement",
                    new String[]{"beside", "overlay"}, new String[]{"بجانب النص · دون خلفية", "فوق النص · بلون الخلفية"});
        choice(context, parent, card, save, "جهة الترجمة بجانب النص", "labelSide",
                new String[]{"auto", "right", "left"}, new String[]{"تلقائي حسب المساحة", "فضّل يمين النص", "فضّل يسار النص"});
        choice(context, parent, card, save, "حجم الترجمة", "matchSize",
                new String[]{"true", "false"}, new String[]{"مثل حجم نص اللعبة", "حجم مخصص"});
        ReadingCardsActivity.number(parent, "حجم الخط المخصص", card.optInt("fontSize", 28), 8, 96, 1, value -> {
            try {
                card.put("fontSize", value);
                save.run();
            } catch (JSONException ignored) {}
        });
    }

    private static void choice(Context context, LinearLayout parent, JSONObject card, Runnable save,
                               String label, String key, String[] values, String[] labels) {
        parent.addView(Ui.text(context, label, 15));
        Spinner spinner = new Spinner(context);
        spinner.setAdapter(new ArrayAdapter<>(context, android.R.layout.simple_spinner_dropdown_item, labels));
        String current = card.optString(key, values[0]);
        spinner.setSelection(Math.max(0, java.util.Arrays.asList(values).indexOf(current)));
        spinner.setContentDescription(label);
        spinner.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override public void onNothingSelected(AdapterView<?> view) {}

            @Override public void onItemSelected(AdapterView<?> view, View row, int index, long id) {
                if (values[index].equals(card.optString(key, values[0]))) return;
                try {
                    card.put(key, "matchSize".equals(key) ? Boolean.valueOf(values[index]) : values[index]);
                    save.run();
                } catch (JSONException ignored) {}
            }
        });
        parent.addView(spinner);
    }
}
