# دليل النشر والتشغيل

حالة هذا الدليل: السكريبتات مكتوبة ومجرَّبة محلياً. **لم تُجرَّب على الاستضافة الفعلية** لأنها لم تُحدَّد بعد. البندان المعلَّقان: النشر التجريبي على قاعدة فارغة في الاستضافة، وتجربة الاسترجاع فيها.

## الملفات

| الملف | الغرض |
|---|---|
| `ENV.md` | كل متغيرات البيئة |
| `build-bundle.ps1` | يبني `efbundle.exe` لتطبيق الـ Migrations بدون SDK على السيرفر |
| `sql/00-group4-legacy-review.sql` | معاينة معرّفات حسابات الموقع وإحالات سطور البيع القديمة قبل ترحيل المجموعة 4 |
| `sql/01-app-login.sql` | حماية سجلات المجموعة الخامسة بالإضافة إلى حساب التشغيل وحظر تعديل وحذف `ActivityLogs` و`StockMovements` و`SupplierEntries` و`CustomerEntries` |
| `backup.ps1` | نسخة يومية أو أسبوعية، تحقق، رفع على Google Drive، وحذف القديم |
| `restore-test.ps1` | يسترجع آخر نسخة على قاعدة `_Restore` ويقارن |

## أول نشر على قاعدة فارغة

1. أنشئ قاعدة فارغة `Elmahata` وحسابين: حساب للـ Migrations (يملك تعديل الجداول)، وحساب التشغيل.
2. على جهاز التطوير: `.\build-bundle.ps1` ثم انقل `efbundle.exe` للسيرفر.
3. شغّله بحساب الـ Migrations:
   ```powershell
   $env:MIGRATION_CONNECTION = '<connection string لحساب الـ Migrations>'
   .\efbundle.exe --connection $env:MIGRATION_CONNECTION
   ```
4. شغّل `sql/01-app-login.sql` بحساب مدير القاعدة بعد الـ Migrations. افحص أن أعمدة `CanInsert` تساوي 1 وأن أعمدة تعديل وحذف السجلات المحمية و`CanCreateTables` تساوي 0. يظل `CanUpdateUsers` بقيمة 1.
5. اضبط متغيرات `ENV.md` (وفيها `Seed__Owner__*` لأول تشغيل فقط) وشغّل الـ API.
6. تأكد: ‏`/health` يرد `200`، ويمكن الدخول بحساب الصاحب، ثم احذف `Seed__Owner__Password`.
7. شغّل `backup.ps1` يدوياً مرة وتأكد من ظهور الملف على Google Drive.

## فحوص المراقبة

| المسار | الاستخدام |
|---|---|
| `/health/live` | يفحص استجابة التطبيق فقط. |
| `/health/ready` | يفحص اتصال قاعدة البيانات قبل توجيه الطلبات إلى التطبيق. يعيد `503` إذا فشل الفحص. |
| `/health` | مسار الفحص الحالي. يعيد نفس نتيجة `/health/ready`. |

يستخدم `/health/live` و`/health/ready` عدادًا مشتركًا مستقلًا لكل عنوان IP، بنفس قيمة `RateLimits__GeneralPerMinute`. استخدم هذين المسارين للمراقبة حتى عند امتلاء حصة طلبات التطبيق. يظل المسار `/health` ضمن حصة التطبيق.

## التحديث

1. خذ نسخة احتياطية (`backup.ps1 -Kind Daily`) قبل أي Migration.
2. راجع البيانات القديمة بالخطوات التالية قبل `AddCustomersAndSales`، ثم شغّل `efbundle.exe` الجديد.
3. أعد تشغيل `sql/01-app-login.sql` بعد الترحيل لتطبيق حماية `CustomerEntries`، ثم انشر الـ API.

### مراجعة البيانات قبل ترحيل المجموعة 4

على قاعدة محدثة حتى `AddSuppliersAndPurchasing`، أوقف الكتابة أثناء الترحيل وشغّل `sql/00-group4-legacy-review.sql`. لو القائمتان فارغتان، شغّل الترحيل مباشرةً.

لكل حساب موقع موجود، طابق `CustomerId` مع هوية عميل مؤكدة، بما فيها الحسابات المحذوفة منطقيًا. أنشئ الجدول المؤقت للتجهيز التالي بحساب الترحيل ثم املأه بالاسم الأصلي، والاسم المهيأ للبحث، ورقم التليفون الأصلي والموحّد بصيغة `+20…` من مصدر موثوق. يجب أن يكون لكل معرّف صف ولكل عميل رقم موحّد فريد.

```sql
CREATE TABLE [dbo].[Group4LegacyCustomerLinks] (
    [CustomerId] int NOT NULL PRIMARY KEY,
    [FullName] nvarchar(200) NOT NULL,
    [SearchName] nvarchar(200) NOT NULL,
    [Phone] nvarchar(30) NOT NULL,
    [NormalizedPhone] nvarchar(20) NOT NULL UNIQUE,
    [IsActive] bit NOT NULL DEFAULT (1)
);
```

يحتفظ الترحيل بالمعرّفات ومعلومات تسجيل الدخول ويزيل جدول التجهيز بعد اكتمال الربط. الخطأ `51041` يعني وجود حساب بدون عميل مطابق. الخطأ `51042` يعني وجود إحالة بيع قديمة؛ راجع معرف القطعة والفرع وسجل البيع مع المسؤول عن البيانات قبل إعادة المحاولة. الجداول الجديدة تبدأ بسجل مبيعات فارغ، لذلك تحتاج الإحالات التاريخية الموجودة إلى خطة ترحيل بيانات معتمدة قبل فرض المفتاح الخارجي.

### فحص صلاحيات المجموعة 4 بعد الترحيل

- بحساب مدير القاعدة، شغّل `sql/01-app-login.sql`. في نتائج الفحص يجب أن يكون `CanInsertCustomerEntries = 1` وأن يكون كل من `CanUpdateCustomerEntries` و`CanDeleteCustomerEntries` و`CanCreateTables` مساوياً للصفر. نفّذ الترحيلات بحساب الترحيل المنفصل.
- منح صلاحية عرض الفواتير `Invoices.View` لا يمنح التصدير أو الطباعة. يتطلب التصدير `Invoices.Export` مع العرض، وتستخدم طباعة الإيصال `Invoices.Print`. عرض الضمان وطباعته لهما `Warranties.View` و`Warranties.Print` على الترتيب.
- تقرير حركة البيع والتكلفة يتطلب `Reports.View` و`Reports.ViewProfit` و`Products.ViewCost`. اختبره على البيئة التجريبية بحساب مصرح وحساب فرع محدود.
- جرّب تنزيل Excel وPDF من الفلاتر نفسها وطباعة إيصال سابق على جهاز الفرع. يستخدم PDF متغير `SalesPdf__License` الموثّق في `ENV.md`.

## النسخ الاحتياطي والاسترجاع

- يومي: كل ليلة، ويُحتفَظ بـ 7 أيام. أسبوعي: كل جمعة، ويُحتفَظ بـ 28 يوماً.
- جدولة `backup.ps1` بـ Task Scheduler على الجهاز الذي يعمل عليه SQL Server.
- `rclone` مثبت وفيه remote اسمه مثلاً `gdrive`، ويُضبط مرة واحدة بـ `rclone config` بحساب Google مخصص للنسخ.
- النسخة غير المجرَّبة ليست نسخة: شغّل `restore-test.ps1` بعد أول نسخة، ثم كل شهر.

## المجموعة ٥ | حماية الدفاتر

بعد تطبيق `AddFinancePayrollSchema` بحساب الترحيل، أعد تشغيل `sql/01-app-login.sql` بحساب الإدارة قبل السماح للنسخة الجديدة بالعمل. راجع نتيجة الفحص الثانية لحساب التطبيق. يجب ظهور الجداول التسعة الخاصة بالمجموعة 5، ولكل منها `CanInsert=1` و`CanUpdate=0` و`CanDelete=0`. أوقف النشر إذا فشل الفحص أو ظهرت قيمة NULL. يعالج التصحيح بقيد عكسي.

عند بدء التطبيق يضيف البذر تسلسلي `MT` للحركة المالية و`PAY` لاستحقاق المرتب وتصنيفي رسوم التحويل والمرتبات للفروع التي تفتقدها. لا يفعّل البذر الفرع ولا ينشئ رصيدًا. راجع منح الصلاحيات المالية لكل دور قبل التشغيل، خصوصًا صلاحية التعامل مع درج آخر وعرض المرتبات. لا يحصل الكاشير الافتراضي على أي منها.

### تجربة تفعيل فرع

ابدأ بمعاينة SQL على نسخة اختبار من بيانات الفرع. راجع السندات القديمة التي تفتقد وردية أو حساب محفظة مثبتًا. احصر المحافظ الفعلية وسجّل مفتاحًا لكل حساب. سجّل العد الفعلي لكل درج نشط وكل محفظة مع دليل العد ووقت المراجعة. سوّ الأموال العالقة في درج جهاز غير نشط قبل التفعيل.

أوقف فتح الورديات وترحيل المدفوعات أثناء الجرد والتفعيل، وأقفل الورديات المفتوحة. استخدم `GET /api/v1/cashbox/branches/{branchId}/activation` لفحص الحالة، و`PUT` على نفس المسار للتفعيل، بصلاحية `Cashbox.Activate`. جرّب المسار على نسخة مسترجعة قبل تفعيل فرع تشغيلي.

يرسل التفعيل `reason` و`drawers` و`wallets`. كل درج يحتاج `terminalId` و`balance`، وكل محفظة تحتاج `paymentMethodId` و`key` و`name` و`balance`. أرسل المصفوفة فارغة عند غياب الحسابات من نوعها، وأرسل رصيد `0` صراحة للحساب الذي جُرد فعلياً وظهر صفراً. يتطلب التفعيل جرد كل درج نشط. عند نجاح التفعيل أو انقطاع الاتصال أثناء الإرسال راجع الحالة بـ `GET`. الطلب الثاني على الفرع المفعّل يرجع `finance_already_active` ويحافظ على جرد البداية المسجل.

طابق مجموع قيود الافتتاح مع أرصدة الحسابات بعد التفعيل. يجب وجود سجل تفعيل واحد لكل فرع وعدم وجود قيد للحساب الصفري. قارن آخر إقفال باللقطة الأصلية وافحص بقاء الفرع الآخر دون تفعيل. إذا فشل الحفظ، افحص عدم وجود سجل تفعيل أو قيود افتتاح قبل إعادة المحاولة بسياق جديد.

### مراجعة ترحيل المجموعة 5

1. اختبر استرجاع النسخة (`restore-test.ps1`) ثم شغّل `sql/00-group5-legacy-review.sql` على القاعدة المسترجعة. احتفظ بنتيجة المعاينة ودليل عد كل حساب في ملف التشغيل.
2. طبّق ترحيلات EF بحساب النشر على النسخة التجريبية، ثم حدّث منح حساب التطبيق بـ `sql/01-app-login.sql`. تحقق من تشغيل اختبار `FinanceProtectionTests` للتأكد من السماح بالإضافة وحماية سجلات المالية الموقعة من التعديل والحذف.
3. شغّل `sql/02-group5-finance-reconcile.sql` على النسخة المهاجرة. النتيجة الفارغة تعني تطابق الفحوصات المدرجة. الصف الظاهر يحدد نوع الاختلاف ومعرّف الفرع والسجل، ليراجع المشغّل أصل القيد قبل المتابعة.
4. بعد تجربة التفعيل على الفرع التجريبي، كرّر المطابقة وقارن آخر إقفال للوردية وعد الأدراج والمحافظ بمستندات العد. في `/api/v1/reports/finance/cutover-history` تظهر السندات المؤرخة قبل لحظة التفعيل في قسم مستقل. تظهر قيود الدفتر من لحظة التفعيل، ويُعرض تمويل البداية مستقلاً عن الداخل التشغيلي. تظهر حسابات السندات التي لا تثبتها البيانات القديمة كغير معيّنة.

في تجربة الاسترجاع اختر اسماً جديداً ينتهي بـ `_Restore` واستعمل `-Keep` للاحتفاظ به للمراجعة. بعض بيئات النشر تسترجع النسخة على خادم معزول مباشرة. في هذه الحالة استخدم اتصالاً يشير إلى القاعدة المسترجعة في أمر ترحيل EF، واتصال التطبيق نفسه عند تجربة التفعيل. وثّق معرّف النسخة وقاعدة التجربة والترحيل الأخير والفروقات قبل الموافقة على تكرار الخطوات على التشغيل.

## المجموعة 6 | مخطط العروض والقسائم

طبّق ترحيل `AddPromotionsAndCoupons` بحساب الترحيل على قاعدة اختبار فارغة وعلى نسخة مستعادة من المجموعة 5. افحص إجماليات إيصال قديم وقيمة المرتجع وأرصدة دفتر الأموال قبل الترحيل وبعده. لا ينشئ الترحيل وثائق تسعير للفواتير السابقة.

بعد الترحيل أعد تشغيل `sql/01-app-login.sql` بحساب الإدارة. يجب أن تُظهر نتيجة الفحص للجداول `CouponDistributions` و`CouponRecipients` و`PriceDocuments` و`PriceLines` و`DiscountAllocations` و`BenefitEvents` القيم `CanInsert=1` و`CanUpdate=0` و`CanDelete=0`. يظل تحديث حالة `BenefitUses` متاحًا داخل معاملة استخدام القسيمة أو العرض.

### مراجعة ترحيل وإقفال المجموعة 6

1. على قاعدة اختبار فارغة وعلى نسخة مجموعات 4 و5 مسترجعة، طبّق بالترتيب `AddPromotionsAndCoupons` ثم `AddWebBenefitReservations` ثم `AddWebPromotionReturnHistory`. راجع آخر ترحيل وتطابق نموذج EF.
2. شغّل `sql/01-app-login.sql` بعد اكتمال الترحيلات. افحص أن `WebPriceReturns` وسجلات الأسعار والتوزيع والأحداث تقبل الإضافة، وأن تعديلها وحذفها مرفوضان لحساب التشغيل. احتفظ بصلاحية التحديث على حالات الحجز والاستخدام.
3. شغّل `sql/03-group6-promotion-reconcile.sql` بعد تمرير عينات البيع والرد والإلغاء والطلب المحجوز. راجع كل صف ظاهر وقارن الإيصال الأصلي وإجماليات حركة البضاعة قبل الترحيل وبعده.
4. راجع منح `Reports.Promotions` مع `Reports.Export` و`Reports.Print` بحسب الدور، ومنح الاعتماد والتوزيع بحسب القناة. وثّق نتيجة رفض التصدير أو الوصول لفرع آخر عند غياب الصلاحية.
5. في تجربة المجموعة 9 استخدم مفتاح محاولة ثابتًا أثناء إعادة الطلب، واتبع [عقد حجز الطلب](../plans/GROUP-06-WEB-ORDER-BENEFITS.md). راجع تحرير الحجز المعلق عند الرفض أو انتهاء المهلة. تتولى خدمة الطلب المخزون عند تنفيذ الطلب المؤكد واسترداده.

احتفظ بنتائج Release وCI وقائمة الترحيلات ونتائج المطابقة مع قرار النشر. تتم تجربة الترحيل والاسترجاع على نسخة الاستضافة قبل التطبيق في التشغيل.

## المجموعة 7 | مراجعة الشحن وتسويات الشركات

1. شغّل `sql/00-group7-legacy-shipping-review.sql` على النسخة المسترجعة قبل الترحيل وبعده. طابق الفواتير القديمة وإجماليات القبض والمرتجعات ورصيد الفاتورة الأصلي. تظل الفواتير القديمة تحت `LEGACY_DELIVERY` ما لم يكن لها رابط شحنة صريح.
2. بعد ترحيل `AddShippingSettlementSchema`، أعد تشغيل `sql/01-app-login.sql` بحساب الإدارة. راجع أن `ShippingEvents` و`ShippingCustomerEffects` و`CarrierEntries` و`CarrierSettlements` و`CarrierAllocations` تقبل الإضافة وتمنع التعديل والحذف لحساب التشغيل. تحديث حالة الشحنة ورصيد الشركة يظل متاحًا.
3. شغّل `sql/04-group7-shipping-reconcile.sql` على نسخة مراجعة ثابتة. راجع كل صف ظاهر، وبالأخص فرق رصيد الشركة، والتخصيصات المفقودة، وحركة الأموال غير المطابقة، وأثر الشحن غير المرحّل إلى دفتر العميل. اعتمد النتائج بعد مطابقتها بالمستندات.

### تجربة الترحيل والاسترجاع قبل النشر

1. خذ نسخة احتياطية قابلة للتحقق قبل الترحيل واسترجعها إلى قاعدة منفصلة. احتفظ بنتيجة مراجعة فواتير التوصيل القديمة على النسخة المسترجعة.
2. طبّق حزمة الترحيلات بحساب الإدارة. تسلسل المجموعة 7 هو `20261214030335_AddShippingSettlementSchema` ثم `20261214170309_AddSaleInvoiceShippingRate` ثم `20261218232036_AddShipmentReturnInspection`. راجع سجل الترحيلات، ثم أعد تطبيق صلاحيات حساب التشغيل وتشغيل الاستعلامين أعلاه.
3. مرّر شحنة من اعتماد البيع إلى التسليم، ثم تسوية جزئية وعكسها. طابق دفتر الشركة وحساب المال وأثر العميل. يجب أن يكون ناتج استعلام المطابقة فارغًا للعينة السليمة. جرّب رفض الشحنة وفحص المرتجع والتأكد من الصلاحيات في فرع آخر.
4. راجع منح ShippingOrders.ConfirmCollection وShippingOrders.AssignRefusalLoss وCarrierSettlements.Create وCarrierSettlements.Reverse بحسب الدور. يحتاج كشف الشركة إلى CarrierStatements.View وإلى CarrierStatements.Export للتصدير. يحتاج تقرير الشحن إلى Reports.Shipping مع Reports.Export أو Reports.Print بحسب العملية.
5. عند فشل مراجعة الترحيل، أوقف الكتابة وجرّب استرجاع نسخة ما قبل الترحيل على قاعدة منفصلة وشغّل الرزمة السابقة عليها. اعتمد إعادة المحاولة بعد مراجعة البيانات التي كُتبت منذ النسخة الاحتياطية وسبب الفشل.

في H2 أثبت `ShippingUpgradeTests` قابلية استرجاع نسخة اختبار المجموعة 6 وإعادة تطبيق الترحيلات، مع ثبات الفاتورة القديمة ورصيدها. نجحت مطابقة التسويات وعكسها في اختبارات SQL. تستخدم التجربة قاعدة `_Test` مخصصة وتحتفظ بملف `*-Group7-H2.bak` في مجلد النسخ الاحتياطية لمثيل SQL Server. تُعاد التجربة على نسخة الاستضافة قبل اعتماد النشر. [نتائج H2](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/81)

## المجموعة ٨ | مراجعة شركات الخدمات

1. استخدم قاعدة اختبار باسم ينتهي بـ `_Test`. استرجع نسخة قبل `AddServiceProviderSchema` عليها، ثم طبّق الترحيلات. اختبر بقاء بيانات الشحن وأن جداول الخدمات تبدأ فارغة عند ترقية نسخة المجموعة ٧، وأعد الترقية بعد استرجاع النسخة.
2. طبّق `sql/01-app-login.sql` بعد الترحيل. تحقّق بحساب التطبيق من رفض تعديل أو حذف سجلات العمليات والتوريدات والإقفالات، ورفض حذف الشركات والماكينات.
3. شغّل `sql/05-group8-service-reconcile.sql` بحساب قراءة على نسخة متسقة. النتيجة الأولى لفروق السلامة ويُتوقّع أن تكون فارغة. النتيجة الثانية لأيام الماكينات المتأخرة عن الإقفال، ويمكن أن تحتوي على نتائج سليمة تشغيليًا. اضبط `@AsOfBusinessDate` على يوم العمل الذي يعرضه التطبيق لاحتساب المتأخرات حتى أمس.
4. يحفظ اختبار `ServiceProviderSchemaTests` نسخة `*-Group8-G.bak` في مجلد النسخ الاحتياطي لـ SQL Server، ويتحقق منها ويسترجعها على قاعدة الاختبار نفسها. اختبر نسخ واسترجاع نسخة من بيئة الاستضافة عند تحديدها.

نجحت تجربة الاسترجاع وإعادة الترقية والمطابقة وصلاحيات التطبيق في G ضمن 1543 اختبار Release وفحوص CI الأربعة. [PR #92](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/92)

بعد نجاح التجربة على نسخة الاستضافة، سجّل الشركات والماكينات برصيد افتتاح فعلي وحدّد يوم بدء التشغيل. [عقد الديسكتوب](../plans/GROUP-08-DESKTOP-HANDOFF.md)

## المجموعة ٩ — تشغيل متجر الويب

1. جهّز نسخة مستعادة، وشغّل ترحيلات EF بحساب الترحيل، ثم طبّق `sql/01-app-login.sql` وشغّل `sql/06-group9-web-reconcile.sql` على نسخة متسقة. نتيجة المطابقة الخالية من الصفوف هي شرط مرور الفحص. أعد فحوص المجموعات ٥ إلى ٨ أيضًا.
2. شغّل التطبيق بحساب التشغيل. اختبر Google ومزودي التحقق والتواصل ومفاتيح Data Protection الدائمة وHTTPS وخصوصية صور الإثبات على الاستضافة.
3. نفّذ طلبًا تجريبيًا وراقب انقضاء الحجز بعد الموعد وتحرير المخزون، ثم نفّذ مسارًا يشمل اعتماد الدفع والتسليم والرد حسب [دليل تجربة النشر](WEB-REHEARSAL.md). اجمع نتيجة الاسترجاع وزمنه قبل اعتماد النشر.
4. استخدم [عقود Angular](../plans/GROUP-09-ANGULAR-HANDOFF.md) و[مصفوفة التغطية](../plans/GROUP-09-CLOSURE.md) لمراجعة الواجهة مقابل الـ API.

## Backend readiness G3 - backup and restore rehearsal

The automated drill uses a synthetic Group 8 database. It takes a copy-only
backup with a checksum, runs VERIFYONLY, restores to a new name and distinct
files, and runs CHECKDB before and after applying the current EF migrations.
It verifies the saved service-provider row and that a second migration run
leaves the same migration history. The pre-upgrade database stays available
during the drill as a rollback reference. Both disposable databases are
removed after the check. The synthetic backup file is written to SQL Server's
backup directory. For a shared SQL Express instance, have its operator remove
only the exact synthetic path listed in the rehearsal output after review.

The drill runs reconciliation scripts 02 through 06 on the restored,
upgraded database. Any integrity row fails the drill. The second result
from script 05 is an operational backlog and is reported separately. The
database permissions check uses the repository grant batches with a
temporary database-only principal. Test the actual runtime and migration
logins separately on the target deployment platform.

Before sending real backups to remote storage, protect the local backup folder
with restricted access and encryption at rest, use an encrypted remote with
restricted access, and keep recovery keys separately under authorized custody.
Review the destination and retention policy before enabling the scheduled job.
Verify that the backup and recovery keys can be retrieved from that destination.
Record backup age and measured recovery time in a protected deployment drill.

For deployment rehearsal, restore a protected copy into an isolated instance
with unique target database and file paths. Keep the original database and
backup intact. Apply migrations with the deployment identity, verify the
runtime identity, and run reconciliation scripts 02 through 06. For rollback,
stop writes, retain the failed copy for investigation, and restore the
pre-upgrade backup on a separate instance or target. Reconcile any writes made
since that backup before reopening. Empty reconciliation results cover the
queries and data exercised by this rehearsal.
