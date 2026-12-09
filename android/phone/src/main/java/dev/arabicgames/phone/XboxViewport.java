// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.content.Context;
import android.view.Gravity;
import android.webkit.WebView;
import android.widget.FrameLayout;

/** Keeps the Xbox page at a usable viewport size and scales its touch surface with it. */
final class XboxViewport extends FrameLayout {
    private final WebView page;
    private final int pageWidth;
    private final int pageHeight;

    XboxViewport(Context context, WebView page) {
        super(context);
        this.page = page;
        pageWidth = Ui.dp(context, 1024);
        pageHeight = Ui.dp(context, 576);
        page.setPivotX(0);
        page.setPivotY(0);
        addView(page, new LayoutParams(pageWidth, pageHeight, Gravity.TOP | Gravity.LEFT));
    }

    @Override protected void onMeasure(int widthSpec, int heightSpec) {
        setMeasuredDimension(MeasureSpec.getSize(widthSpec), MeasureSpec.getSize(heightSpec));
        page.measure(MeasureSpec.makeMeasureSpec(pageWidth, MeasureSpec.EXACTLY),
                MeasureSpec.makeMeasureSpec(pageHeight, MeasureSpec.EXACTLY));
    }

    @Override protected void onLayout(boolean changed, int left, int top, int right, int bottom) {
        page.layout(0, 0, pageWidth, pageHeight);
        float scale = Math.min(getWidth() / (float) pageWidth, getHeight() / (float) pageHeight);
        if (scale <= 0) return;
        page.setScaleX(scale);
        page.setScaleY(scale);
        page.setTranslationX((getWidth() - pageWidth * scale) / 2);
        page.setTranslationY((getHeight() - pageHeight * scale) / 2);
    }
}
