// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;

public final class PhoneSetup extends Activity {
    private int step;
    private String display;
    private LinearLayout content;
    private android.widget.TextView engineStatus;

    static void show(Activity activity) {
        activity.startActivity(new Intent(activity, PhoneSetup.class));
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        display = getSharedPreferences("reading", 0).getString("displayTarget", "tv");
        if (state != null) {
            step = state.getInt("step");
            display = state.getString("display", display);
        }
        render();
    }

    @Override protected void onSaveInstanceState(Bundle state) {
        state.putInt("step", step);
        state.putString("display", display);
        super.onSaveInstanceState(state);
    }

    @Override protected void onResume(){
        super.onResume();
        if(engineStatus!=null)engineStatus.setText(engineSummary());
        if(step==1)render();
    }

    private String engineSummary(){
        String provider=AiPreferences.provider(this);
        return "المحرك المختار: "+AiPreferences.label(provider)
            +(AiPreferences.LOCAL.equals(provider)&&!Status.modelReady?"، يحتاج تجهيز العربية أول مرة.":"");
    }

    private void render() {
        engineStatus=null;
        boolean skipPair="phone".equals(display);
        int count=skipPair?4:5;
        int progress=skipPair&&step>1?step:step+1;
        content = page(this, "إعداد Dex · "+progress+" / "+count, switch (step) {
            case 0 -> "أين تريد عرض الترجمة؟";
            case 1 -> "ربط شاشة العرض";
            case 2 -> "اختر مصدر اللعبة";
            case 3 -> "جهّز محرك الترجمة";
            default -> "ابدأ جلسة الترجمة";
        }, false);
        if (step == 0) {
            choice(this, content, "Android TV أو Google TV", "الربط برمز الشاشة", () -> selectDisplay("tv"));
            choice(this, content, "شاشة عبر المتصفح", "العرض برابط أو رمز QR", () -> selectDisplay("web"));
            choice(this, content, "شاشة الجوال", "الترجمة فوق اللعبة", () -> selectDisplay("phone"));
        } else if (step == 1) {
            content.addView(Ui.text(this, "وصّل الجوال والشاشة بالشبكة نفسها.", 15));
            if(display.equals("tv"))SecondScreenActivity.installTv(this,Ui.fold(this,content,"طريقة تثبيت Dex على التلفزيون"));
            SecondaryUi.button(this, content, display.equals("tv") ? "فتح صفحة الاقتران" : "عرض رمز QR", true,
                () -> startActivity(SecondScreenActivity.intent(this, display)));
            boolean linked=ConnectionBar.connectedScreens()>0;
            content.addView(Ui.text(this,linked?"الشاشة متصلة.":"ما وصل اتصال الشاشة بعد. تقدر تكمل وتربطها بعدين.",14));
            SecondaryUi.button(this, content, linked?"متابعة إلى المصدر":"متابعة والربط لاحقًا", false, () -> go(2));
        } else if (step == 2) {
            SourcePathsActivity.choices(this, content, source -> {
                SourcePathsActivity.select(this, source);
                go(3);
            });
        } else if(step==3) {
            engineStatus=Ui.text(this,engineSummary(),15);
            content.addView(engineStatus);
            content.addView(Ui.text(this,"للاستخدام بدون إنترنت جهّز نموذج العربية. لو اخترت محركًا عبر الإنترنت، احفظ إعداد الخدمة واختبرها.",14));
            SecondaryUi.button(this, content, "فتح المترجم", true, () -> LiveTools.navigate(this,AiSettingsActivity.class));
            SecondaryUi.button(this, content, "متابعة إلى التشغيل", false, () -> go(4));
        } else {
            content.addView(Ui.text(this,"فعّل النص الإنجليزي من إعدادات اللعبة. بعد ظهور الصورة، اضغط «بدء الترجمة» داخل جلسة اللعب.",15));
            SourcePathsActivity.details(this, content, SourcePathsActivity.selected(this));
            SecondaryUi.button(this, content, "مناطق القراءة", false, () -> startActivity(new Intent(this, ReadingCardsActivity.class)));
            SecondaryUi.button(this, content, "الرئيسية", false, this::finish);
        }
        if (step > 0) SecondaryUi.button(this, content, "رجوع", false, this::onBackPressed);
    }

    private void selectDisplay(String target) {
        display = target;
        getSharedPreferences("reading", 0).edit().putString("displayTarget", target)
            .putBoolean("showCaptions", target.equals("phone")).apply();
        go(target.equals("phone") ? 2 : 1);
    }

    private void go(int next) {
        step = next;
        render();
    }

    @Override public void onBackPressed() {
        if (step == 0) finish();
        else go(step == 2 && display.equals("phone") ? 0 : step - 1);
    }

    static LinearLayout page(Activity activity, String section, String title, boolean navigation) {
        LinearLayout root = Ui.column(activity);
        root.setBackgroundColor(Ui.BG);
        int margin = Ui.dp(activity, 18);
        root.setPadding(margin, margin, margin, margin);
        SecondaryUi.heading(activity,root,section,title);
        ScrollView scroll = new ScrollView(activity);
        scroll.setFillViewport(true);
        scroll.setBackgroundColor(Ui.BG);
        scroll.addView(root);
        if (navigation) Ui.page(activity, scroll);
        else {
            PhoneInsets.fit(scroll);
            activity.setContentView(scroll);
        }
        return root;
    }

    static void choice(Activity activity, LinearLayout parent, String title, String description, Runnable action) {
        LinearLayout card = SecondaryUi.card(activity,parent,null);
        card.setBackground(HomeDashboard.tap(activity,HomeDashboard.SURFACE,HomeDashboard.EDGE,16));
        LinearLayout row = new LinearLayout(activity);
        row.setGravity(Gravity.CENTER_VERTICAL);
        ImageView icon = new ImageView(activity);
        icon.setImageResource(activity instanceof SourcePathsActivity ? R.drawable.nav_source : R.drawable.nav_cast);
        icon.setColorFilter(Ui.ACCENT);
        int iconSize = Ui.dp(activity, 28);
        row.addView(icon, new LinearLayout.LayoutParams(iconSize, iconSize));
        LinearLayout labels = Ui.column(activity);
        labels.setPaddingRelative(Ui.dp(activity, 14), 0, 0, 0);
        var heading = Ui.text(activity, title, 18);
        heading.setTypeface(CaptionVisual.font(activity, "noto"), android.graphics.Typeface.BOLD);
        heading.setTextAlignment(View.TEXT_ALIGNMENT_GRAVITY);
        heading.setGravity(Gravity.RIGHT);
        labels.addView(heading);
        var hint = Ui.text(activity, description, 13);
        hint.setTextColor(Ui.MUTED);
        labels.addView(hint);
        row.addView(labels,new LinearLayout.LayoutParams(0,-2,1));
        android.widget.TextView arrow=HomeDashboard.label(activity,"‹",20,HomeDashboard.SECONDARY,false);
        arrow.setTextDirection(View.TEXT_DIRECTION_LTR);
        arrow.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        row.addView(arrow);
        card.addView(row);
        card.setFocusable(true);
        card.setContentDescription(title + "، " + description);
        card.setOnClickListener(view -> action.run());
    }
}
