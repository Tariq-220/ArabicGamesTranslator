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
        if (option == null) {
            android.widget.TextView current=HomeDashboard.label(this,
                "المصدر الحالي: "+label(selected(this)),13,HomeDashboard.MINT,true);
            current.setPaddingRelative(Ui.dp(this,12),Ui.dp(this,10),Ui.dp(this,12),Ui.dp(this,10));
            current.setBackground(HomeDashboard.shape(this,HomeDashboard.SURFACE,HomeDashboard.EDGE,14));
            LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,-2);
            p.bottomMargin=Ui.dp(this,14);
            content.addView(current,p);
            choices(this, content, this::show);
        }
        else {
            select(this, option);
            details(this, content, option);
            SecondaryUi.button(this, content, "تغيير المصدر", false, () -> show(null));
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
        String[] steps = switch (source) {
            case "ps5" -> new String[]{
                "في PS5 افتح الإعدادات ← النظام ← اللعب عن بُعد، ثم فعّله.",
                "وصّل الهاتف وPS5 بالشبكة نفسها. داخل Dex سجّل الدخول إلى PlayStation، ثم اختر جهازك.",
                "افتح ربط جهاز في إعدادات اللعب عن بُعد على PS5، وأدخل الرمز في Dex. بعد ظهور اللعبة ابدأ الترجمة."
            };
            case "xbox" -> new String[]{
                "في Xbox افتح الإعدادات ← الأجهزة والاتصالات ← الميزات البعيدة، وفعّلها.",
                "افتح Xbox في Dex وسجّل الدخول بحساب Microsoft المرتبط بالجهاز.",
                "اختر جهاز Xbox وشغّل البث، ثم اضغط بدء الترجمة بعد ظهور اللعبة."
            };
            case "pc" -> new String[]{"اختر نافذة اللعبة في Dex على Windows، ثم اكتشف الكمبيوتر من تطبيق الشاشة."};
            default -> new String[]{"افتح تطبيق البث، ثم اسمح لـ Dex بمشاركة الشاشة."};
        };
        String action = switch (source) {
            case "ps5" -> "ربط PlayStation 5";
            case "pc" -> "إعداد شاشة العرض";
            case "capture" -> "بدء مشاركة الشاشة";
            default -> "فتح Xbox";
        };
        SecondaryUi.button(activity,content,action,true,()->launch(activity,source));
        LinearLayout help=SecondaryUi.fold(activity,content,"خطوات الإعداد لأول مرة");
        for(int i=0;i<steps.length;i++)help.addView(Ui.text(activity,(i+1)+". "+steps[i],15));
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
