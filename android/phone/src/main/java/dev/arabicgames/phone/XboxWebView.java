// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.content.Context;
import android.webkit.WebView;
import java.util.function.BooleanSupplier;

/** Preserve the renderer's window visibility only when a playing session is explicitly kept at lock. */
final class XboxWebView extends WebView {
    private final BooleanSupplier lockedPlayback;
    private int windowVisibility = VISIBLE;

    XboxWebView(Context context, BooleanSupplier lockedPlayback) {
        super(context);
        this.lockedPlayback = lockedPlayback;
    }

    @Override protected void onWindowVisibilityChanged(int visibility) {
        windowVisibility = visibility;
        updatePlaybackVisibility();
    }

    void updatePlaybackVisibility() {
        super.onWindowVisibilityChanged(lockedPlayback != null && lockedPlayback.getAsBoolean()
                ? VISIBLE : windowVisibility);
    }
}
