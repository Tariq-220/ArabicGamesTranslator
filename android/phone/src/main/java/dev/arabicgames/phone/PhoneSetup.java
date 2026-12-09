// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;

final class PhoneSetup {
    static void show(Activity activity) {
        String[] displays={"Android TV أو Google TV","شاشة ثانية عبر المتصفح","الجوال"};
        new AlertDialog.Builder(activity).setTitle("١ من ٣ · أين تعرض الترجمة؟")
            .setItems(displays,(dialog,index)->prepare(activity,index))
            .setNegativeButton("لاحقًا",null).show();
    }

    private static void prepare(Activity activity,int display) {
        String guide=display==0?"افتح Dex على التلفزيون. وصّل الجهازين بالشبكة نفسها ثم اختر اكتشاف الجوال ووافق على رمز الربط.":
            display==1?"افتح «العرض على» من الشريط السفلي واختر الشاشة الثانية. افتح رابط العرض على جهاز متصل بالشبكة نفسها.":
            "فعّل «الترجمة على اللعبة» في الرئيسية، ثم فعّل النص الإنجليزي داخل اللعبة.";
        new AlertDialog.Builder(activity).setTitle("٢ من ٣ · تجهيز العرض").setMessage(guide)
            .setPositiveButton("التالي",(d,w)->source(activity,display))
            .setNegativeButton("رجوع",(d,w)->show(activity)).show();
    }

    private static void source(Activity activity,int display) {
        String[] sources={"Xbox","PlayStation 5","الكمبيوتر أو مصدر آخر"};
        new AlertDialog.Builder(activity).setTitle("٣ من ٣ · مصدر اللعبة").setItems(sources,(d,i)->{
            activity.getSharedPreferences("reading",Context.MODE_PRIVATE).edit()
                .putString("playerSource",new String[]{"xbox","ps5","other"}[i]).putInt("setupDisplay",display).apply();
            activity.getPreferences(0).edit().putBoolean("setupComplete",true).apply();
        }).setNegativeButton("رجوع",(d,w)->prepare(activity,display)).show();
    }
}
