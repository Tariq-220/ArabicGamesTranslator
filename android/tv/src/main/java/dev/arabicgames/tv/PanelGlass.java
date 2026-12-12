// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.tv;

import android.graphics.Color;
import android.graphics.RenderEffect;
import android.graphics.Shader;
import android.graphics.drawable.GradientDrawable;
import android.os.Build;
import android.view.View;

final class PanelGlass {
    private PanelGlass() {}

    static void apply(View panel, View glow, boolean enabled, int strength) {
        float density = panel.getResources().getDisplayMetrics().density;
        int intensity = Math.max(0, Math.min(100, strength));
        GradientDrawable surface = new GradientDrawable(
                GradientDrawable.Orientation.TL_BR, enabled
                ? new int[]{Color.argb(175 + intensity / 3, 26, 42, 63), 0xcf0a1422, 0xd0182c3c}
                : new int[]{0xf00b0d16, 0xf00b0d16});
        surface.setCornerRadius(20 * density);
        if (enabled) surface.setStroke(Math.max(1, (int) density), 0x78cadfff);
        panel.setBackground(surface);
        GradientDrawable color = new GradientDrawable(
                GradientDrawable.Orientation.TR_BL, new int[]{0x9b3568ab, 0x1d223d68, 0x7b369f9f});
        color.setCornerRadius(20 * density);
        glow.setBackground(color);
        glow.setAlpha(enabled ? intensity / 100f : 0f);
        if (Build.VERSION.SDK_INT >= 31) {
            float radius = Math.max(1, intensity * .18f * density);
            glow.setRenderEffect(enabled ? RenderEffect.createBlurEffect(radius, radius, Shader.TileMode.CLAMP) : null);
        }
    }
}
