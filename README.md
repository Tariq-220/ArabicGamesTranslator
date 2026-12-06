[دليل التسليم ومتابعة التطوير](HANDOFF.md) · [التنزيل حسب الجهاز](DOWNLOADS.md) · [تشغيل PS5 المباشر](docs/PS5-TV-REPAIR-2026-11-18.md)

# ArabicGamesTranslator

مترجم ترجمات الألعاب إلى العربية على Windows وAndroid. مبني على Sefflex/GameTranslator (AGPL-3.0-only)، مع قارئ Xbox عبر Remote Play وخيارات Google بدون مفتاح، Gemini، DeepL، والنماذج المحلية QuickMT/Jisr/HY-MT على الكمبيوتر.

## التنزيل والتحديث
[أداة التفعيل الصغيرة مرة واحدة](https://github.com/Tariq-220/ArabicGamesTranslator/releases/latest/download/ArabicGames-Enable-AutoUpdate.zip): فك الضغط وشغّل Enable-AutoUpdate.cmd؛ ستنزّل النسخة الكاملة وتثبتها تلقائيًا.

نزّل حزمة Windows من [Releases](https://github.com/Tariq-220/ArabicGamesTranslator/releases/latest)، وفك الضغط وشغّل Install.cmd مرة واحدة. التطبيق يفحص الإصدارات ويحمّل الجديد تلقائيًا خارج جلسة اللعب. ثبّت التحديث من زر التطبيق عند الانتهاء. مفاتيح API تبقى مشفرة في مجلد بيانات مستخدم Windows ولا تُرفع للمستودع.

## البناء والنشر
إصدار المشروع الحالي موزّع على فروع تطوير مستقلة؛ راجع [HANDOFF.md](HANDOFF.md) قبل البناء أو النشر. سير عمل الإصدار الكامل يُشغّل يدويًا من GitHub Actions، وتوجد خطوة مراجعة قبل النشر العام. لا يكفي تغيير `release/version.json` أو الدفع إلى `main` لإطلاق إصدار. لا تضع مفاتيح API أو PAT أو سجلات اللعب في الملفات؛ استخدم مخازن الأسرار المخصصة عند الحاجة.

## حدود النسخة
الربط الحالي عبر Remote Play؛ لا يوجد ادعاء باتصال Xbox أصلي مدمج. QuickMT يعمل على الكمبيوتر حاليًا وليس داخل Android. أداء ودقة المحركات يختلفان. خاصية حساس القرب على Android تجريبية وتعتمد على الجهاز. أجزاء التحديث والتنزيل مختبرة ببروتوكولات وملفات بديلة؛ الاختبار المادي للكونسول وTV مطلوب.

## المصدر والتراخيص
[المشروع الأصلي](https://gitlab.com/sefflex/GameTranslator)، AGPL-3.0-only. يحتفظ المصدر بحقوق المؤلف والإشعارات. النماذج والمكتبات المرفقة لها تراخيص مستقلة موضحة في NOTICE وlocal-engine. المصدر الموافق للإصدارات داخل حزم التنزيل أيضًا.
