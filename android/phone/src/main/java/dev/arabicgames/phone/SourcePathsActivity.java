// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;
import android.widget.LinearLayout;
import java.util.function.Consumer;

public final class SourcePathsActivity extends Activity {
    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        show(null);
    }

    private void show(String option) {
        LinearLayout content = PhoneSetup.page(this, "المصدر", option == null ? "اختر جهاز اللعب" : label(option), true);
        if (option == null) choices(this, content, this::show);
        else {
            select(this, option);
            details(this, content, option);
            Ui.button(this, content, "تغيير المصدر", false, () -> show(null));
        }
    }

    static String selected(Activity activity) {
        String value = activity.getSharedPreferences("reading", 0).getString("playerSource", "xbox");
        return "other".equals(value) ? "pc" : value;
    }

    static void select(Activity activity, String source) {
        activity.getSharedPreferences("reading", 0).edit().putString("playerSource", source).apply();
    }

    static String label(String source) {
        return switch (source) {
            case "ps5" -> "PlayStation 5";
            case "pc" -> "الكمبيوتر";
            case "capture" -> "مشاركة الشاشة";
            default -> "Xbox";
        };
    }

    static void choices(Activity activity, LinearLayout content, Consumer<String> selected) {
        PhoneSetup.choice(activity, content, "Xbox", "اللعب عن بُعد داخل Dex", () -> selected.accept("xbox"));
        PhoneSetup.choice(activity, content, "PlayStation 5", "الربط المباشر مع الجهاز", () -> selected.accept("ps5"));
        PhoneSetup.choice(activity, content, "الكمبيوتر", "ترجمة من Dex على Windows", () -> selected.accept("pc"));
        PhoneSetup.choice(activity, content, "مشاركة الشاشة", "قراءة تطبيق بث مفتوح على الجوال", () -> selected.accept("capture"));
    }

    static void details(Activity activity, LinearLayout content, String source) {
        String guide = switch (source) {
            case "ps5" -> "فعّل اللعب عن بُعد على PS5، ثم سجّل الدخول واربط الجهاز.";
            case "pc" -> "اختر نافذة اللعبة في Dex على Windows، ثم اختر الكمبيوتر من تطبيق الشاشة.";
            case "capture" -> "افتح تطبيق البث، ثم اسمح لـ Dex بمشاركة الشاشة.";
            default -> "فعّل اللعب عن بُعد في Xbox، ثم افتح البث واختر جهازك.";
        };
        content.addView(Ui.text(activity, guide, 15));
        String action = switch (source) {
            case "ps5" -> "ربط PlayStation 5";
            case "pc" -> "إعداد شاشة العرض";
            case "capture" -> "بدء مشاركة الشاشة";
            default -> "فتح Xbox";
        };
        Ui.button(activity, content, action, true, () -> launch(activity, source));
    }

    static void launch(Activity activity, String source) {
        if ("pc".equals(source)) {
            activity.startActivity(SecondScreenActivity.intent(activity, "pc"));
            return;
        }
        Activity player = LiveTools.player();
        if (player != null) {
            LiveTools.returnToPlayer(activity);
            return;
        }
        Class<? extends Activity> page = switch (source) {
            case "ps5" -> NativePlayStationActivity.class;
            case "capture" -> PlayStationActivity.class;
            default -> XboxActivity.class;
        };
        Intent intent=new Intent(activity,page);
        if("capture".equals(source))intent.putExtra(PlayStationActivity.GENERIC_CAPTURE,true);
        else intent.addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT);
        activity.startActivity(intent);
    }
}
