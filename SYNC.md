# تسليم مشروع Dex

آخر تحقق من GitHub في 17 ديسمبر 2026. فروع المتابعة التالية هي نقطة البداية لكل منصة. تتضمن هذه الصفحة حالة الكود والإصدارات ونتائج التحقق السابقة. هذا التسليم وثّق الموجود وحفظ العمل المتبقي من دون بناء تطبيق أو تغيير توقيعه أو نشر إصدار.

## قاعدة العمل للحسابين

1. قبل بدء أو استكمال أي عمل على Dex، نفّذ `git fetch` واقرأ آخر `SYNC.md` من فرع `dex-sync`. استكمل المهمة من الفرع والـcommit المسجّلين لها. إذا كان فرع العمل على GitHub أحدث من السجل، افحص الفرق وحدّث الحالة قبل البدء. تجنّب الاستئناف من نسخة محلية قديمة.
2. بعد كل دفعة، حتى إذا كانت غير مكتملة، احفظ تغييراتها بـ`commit` وارفعها بـ`push` على فرع العمل. ثم حدّث `SYNC.md` باسم الفرع والـcommit، وما اكتمل، وما يحتاج تحققًا أو متابعة، وارفعه إلى `dex-sync`.
3. تحقّق من ظهور commit العمل وتحديث `SYNC.md` على GitHub قبل اعتبار الدفعة محفوظة. إذا فشل أي رفع، اذكر أي جزء ما زال محليًا.
4. استبعد مفاتيح API والتوقيع وبيانات الحساب وأي إعدادات شخصية أو سجلات خام. الدمج ونشر الإصدارات يحتاجان إذنًا صريحًا.

الأوامر التالية تعمل أيضًا عندما تكون النسخة المحلية مهيأة لجلب فرع واحد فقط.

```sh
git fetch origin refs/heads/dex-sync:refs/remotes/origin/dex-sync
git show origin/dex-sync:SYNC.md
```

## التحديث داخل Dex والرجوع

- التحديث OTA داخل التطبيق هو طريقة التوزيع المعتادة بعد إذن النشر. تحقّق من القناة والتوافق والبصمة على الجهاز قبل اعتماد الإصدار في التسليم. لا تعتمد مسودة GitHub للمستخدمين لأن العميل لا يرى المسودات. لا تضف رابط تحميل يدويًا إلا بطلب أو عند تعذر OTA مع توضيح السبب.
- **Windows** فحص المستقر من إصدار GitHub العام، وأُضيف خيار Preview اختياري يقرأ الإصدارات التجريبية العلنية. ينزّل Dex التحديث ويتحقق من بصمته، والتثبيت وإعادة التشغيل بعد موافقة المستخدم. النسخ الحالية التي تقرأ `releases/latest` وحده تحتاج إصدارًا مستقرًا عامًا برقم أعلى من النسخة المثبّتة للوصول إلى هذه الميزة دون تنزيل يدوي. يجب اعتماد هذا الإصدار صراحة قبل نشره.
- **رجوع Windows** يستعمل الزر النسخة السابقة المسجّلة في `previous.json` داخل مجلد تثبيت Dex، ويتحقق من المسار ووجود التطبيق وأنها أقدم. يبدّل سجل النسخة النشطة ويحتفظ بمجلد النسخة الأحدث وبيانات التطبيق. هذا الزر يعتمد وجود النسخة السابقة على الجهاز. ما زال مسار الرجوع الطارئ المحدد 0.5.32 موجودًا.
- **Phone وTV** أُضيف خيار يدوي للبحث عن حزمة استعادة OTA داخل شاشة التحديثات. أندرويد يرفض تثبيت APK برقم بناء أقل في التثبيت العادي؛ الاستعادة توصل السلوك القديم المتوافق في APK بنفس معرّف الحزمة والتوقيع وبرقم بناء `versionCode` أعلى من المثبّت، و`versionName` جديد يطابق رقم التسليم. تحقّق من توافق البيانات الحديثة، واحتفظ بصفحة التحديثات الحالية داخل حزمة الاستعادة. التنزيل التلقائي العادي يتجاهل حزم الاستعادة، والمستخدم يوافق قبل تثبيتها.
- **شكل حزمة الاستعادة** مثال Preview للجوال `Dex-Phone-0.5.33-Restore-0.5.31-Preview-arm64.apk` وللتلفزيون `Dex-TV-0.4.22-Restore-0.4.20-Preview.apk`. الرقم الأول مثال لرقم التسليم الجديد، والثاني للسلوك المستعاد. ثبّت النسخة فوق التطبيق الموجود بعد اختبار توافق بياناته على جهاز تجريبي. هذه أسماء توضيحية. لم تُبنَ أو تُوقّع أو تُنشر حزمة استعادة في هذه الدفعة.
- **تحقّق هذه الدفعة** نجحت محاكاة تحديد قناة Windows وإهمال المسودة والإصدار الأقدم، واختبار PowerShell لتبديل النسخة مع الحفاظ على الملفات ورفض سجل قديم. نجحت اختبارات Java الأربعة لفلترة الأصول، بما فيها حزم استعادة Phone وTV. ما زال المطلوب اختبار واجهة Windows وOTA كامل على Windows، وبناء حزمة استعادة معتمدة وتجربة الترقيات والرجوع والبيانات على Phone وTV قبل التفعيل الفعلي.

## Windows

- **فرع المتابعة** [work/dex-windows](https://github.com/Tariq-220/ArabicGamesTranslator/tree/work/dex-windows) عند [`1b225c6b223643f996d7f74ab19f53c112a06655`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/1b225c6b223643f996d7f74ab19f53c112a06655)، ويشمل تسمية حزم التثبيت برقم الإصدار واختيار قناة التحديث والرجوع للنسخة المحلية السابقة. آخر إصلاح لعرض Windows هو [`73110e2`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/73110e2656df9edd6e79b95f494d87d80c51dfa8). يطابق تموضع البطاقات على التلفزيون حدود فيديو Xbox، ويوقف التصغير التلقائي، وينقل تشغيل المحرك المحلي إلى تبويبه.
- **آخر إصدار عام** [0.5.36](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/v0.5.36) من [`6b11f2d`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/6b11f2d0d7dbc4f4737328d9c17b8bee0ef12aec). الأصل المرفق حزمة تحديث Windows. [تحميل حزمة التحديث](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/v0.5.36/ArabicGames-Windows-0.5.36-Update.zip)
- **آخر Draft** [Preview 0.5.39](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/untagged-0685bab6eef1b76fe1c3) من [`d327e25`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/d327e258b9a96e2c869ddde0a9e7f10e78763134). يتضمن Dex Setup وحزم التثبيت والتحديث. روابط المسودات تحتاج صلاحية على المستودع. وما زالت [0.5.38](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/untagged-059e80df5ee829235d27) و[0.5.37](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/untagged-16a10d6196529928c122) مسودتين أقدم.
- **التحقق** نجح [بناء واختبارات 0.5.39](https://github.com/Tariq-220/ArabicGamesTranslator/actions/runs/49848776387) و[تحقق الإصلاح بعد المسودة](https://github.com/Tariq-220/ArabicGamesTranslator/actions/runs/49938140371). إصلاح حدود الفيديو أحدث من الـDraft ومحفوظ في فرع المتابعة.
- **تسمية البناء التالي** يستخرج التغليف الرقم من `release/version.json` ويسمّي الملفات `Dex-Setup-<version>.exe` و`Dex-Setup-<version>-Preview.zip`. اختُبر إنتاج اسمين مختلفين بمحاكاة Inno Setup؛ بناء Windows الفعلي لم يُشغّل لهذا التعديل. المسودتان القديمتان تحتفظان باسم `Dex-Setup.exe`، ويُعرف مصدر كل واحدة من صفحة المسودة والـcommit أعلاه.
- **معرّف كل حزمة** عند البناء المصرّح به، سجّل في هذا الملف رقم النسخة والقناة وفرع المصدر والـcommit ورابط الحزمة وبصمة SHA-256. لنسخة اختبار بُنيت من commit مختلف استخدم رقم إصدار مختلف قبل إرفاقها. يتضمن مخرج CI اسم المثبّت الجديد داخل حزمة Preview؛ إذا تطلّب النشر رابط EXE مباشرًا فأرفق الملف بالاسم المرقّم بعد الإذن.
- **باقي على الأجهزة** قارن اللقطة نفسها بين «مناطق القراءة» والتلفزيون عند استخدام مشغّل Xbox الداخلي. تحقق من تغطية الإنجليزي في الخريطة، ومحاذاة القوائم والأزرار وحجم الخط على TV، ومن بقاء نافذة Dex عند بدء الترجمة.

## Phone — Android

- **فرع المتابعة** [work/dex-phone](https://github.com/Tariq-220/ArabicGamesTranslator/tree/work/dex-phone) عند [`6e8ecd020d869b667b8c730754620f0a47e85cfa`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/6e8ecd020d869b667b8c730754620f0a47e85cfa).
- **آخر إصدار منشور** [Dex Phone Preview 0.5.32](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/phone-v0.5.32-preview)، من commit الإصدار المشار إليه في GitHub. متاح على قناة Preview داخل التطبيق؛ كود الاستعادة أحدث منه ومحفوظ في فرع المتابعة. لا يوجد Draft أحدث للجوال بحسب قائمة الإصدارات وقت التحقق. [تحميل APK](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/phone-v0.5.32-preview/Dex-Phone-0.5.32-Preview-arm64.apk)
- **آخر قناة مستقرة** [ArabicGames Phone 0.5.2](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/v0.5.23/ArabicGames-Phone-0.5.2-arm64.apk) ضمن [إصدار المستودع v0.5.23](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/v0.5.23).
- **التحقق** نجح بناء Preview و66 اختبارًا، منها استعادة مشغّل Xbox في الاختبار، وتمييز بطاقة جوال السيارة المستوردة، وفصل تسميات الأزرار. نجح اختبار JavaScript لالتقاط الفيديو ومحاكاة القفل، وتحقق تنزيل APK وبصمته وتطابق توقيعه مع 0.5.31.
- **باقي على الأجهزة** قِس ظهور الحوار والشاشة مشغّلة ثم مطفأة، واختبر التبديل السريع بين الخريطة والقوائم، والأزرار، ورسائل جوال السيارة. تحقق من حسّاس القرب، والحرارة والبطارية خلال جلسة طويلة. سبب انقطاع بث Xbox على جهاز المستخدم الآخر ما زال غير مؤكد، واستعادة WebView أحد مسارات التعافي.

## TV — Android TV / Google TV

- **فرع المتابعة** [work/dex-tv](https://github.com/Tariq-220/ArabicGamesTranslator/tree/work/dex-tv) عند [`0a84c3445e7d20538e3fe232a2368dc92cc3bf6d`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/0a84c3445e7d20538e3fe232a2368dc92cc3bf6d).
- **آخر إصدار منشور** [Dex TV Preview 0.4.21](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/tv-v0.4.21-preview)، من commit الإصدار المشار إليه في GitHub. متاح على قناة Preview داخل التطبيق؛ كود الاستعادة أحدث منه ومحفوظ في فرع المتابعة. لا يوجد Draft أحدث للتلفزيون بحسب قائمة الإصدارات وقت التحقق. [تحميل APK](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/tv-v0.4.21-preview/Dex-TV-0.4.21-Preview.apk)
- **آخر قناة مستقرة** [ArabicGames TV 0.4.10](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/v0.5.23/ArabicGames-TV-0.4.10.apk) ضمن [إصدار المستودع v0.5.23](https://github.com/Tariq-220/ArabicGamesTranslator/releases/tag/v0.5.23).
- **التحقق** نجح البناء و10 اختبارات تشمل الاكتشاف، والاتصال المحلي ووصول الترجمة عبر HTTP، وإدخال المنفذ المستقل. تحقق تنزيل APK وبصمته وتطابق توقيعه مع 0.4.20.
- **باقي على الأجهزة** اختبر رمز الشاشة والاكتشاف وطلب الموافقة وربط العنوان اليدوي على التلفزيون الفعلي مع Shizzi شغّالًا. وتحقق من موضع البطاقات عند وصولها من Windows عبر HDMI.

## العمل المحفوظ خارج الإصدارات

- [work/dex-shared-memory](https://github.com/Tariq-220/ArabicGamesTranslator/tree/work/dex-shared-memory) عند [`8e612434d4e26caccaf1c53ea9ee3248345d234b`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/8e612434d4e26caccaf1c53ea9ee3248345d234b). نموذج تخزين محلي لـSQLite مع اختباراته الثلاثة الناجحة. ما زال يحتاج ربطًا مصرحًا به مع التطبيقات، والتحقق من دورة الموافقة والتصحيح قبل تشغيل أي مزامنة بين الأجهزة. الاستيراد اليدوي من سجل Windows في تطبيق Phone ميزة أخرى متاحة في Preview.
- [أرشيف تعديل حزم Windows](https://github.com/Tariq-220/ArabicGamesTranslator/blob/archive/dex-windows-card-editor/docs/handoff/windows-75b2637-release-workflow.patch) عند [`1518c9e78eafc5b05265b15f6bce68d7ed34bbfd`](https://github.com/Tariq-220/ArabicGamesTranslator/commit/1518c9e78eafc5b05265b15f6bce68d7ed34bbfd). هذا نص الفرق الفريد من الفرع المحلي القديم `work/windows-card-editor` عند `517f42175cdef59eaa60584fff710903c3c75919`. رفض GitHub رفع الفرع القديم لأن صلاحية OAuth لا تشمل تعديل workflows. حُفظ الفرق للمراجعة من دون تفعيل الـworkflow أو استبدال الفرع البعيد. فرع المتابعة المعتمد هو `work/dex-windows`.
- لا يوجد تعديل تطبيق غير محفوظ في نسختي العمل اللتين فُحصتا. تُرك ملف التعليمات المحلي خارج GitHub. لم تُرفع مفاتيح أو إعدادات شخصية أو سجلات خام.
