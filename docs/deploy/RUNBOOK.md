# دليل النشر والتشغيل

حالة هذا الدليل: السكريبتات مكتوبة ومجرَّبة محلياً. **لم تُجرَّب على الاستضافة الفعلية** لأنها لم تُحدَّد بعد. البندان المعلَّقان: النشر التجريبي على قاعدة فارغة في الاستضافة، وتجربة الاسترجاع فيها.

## الملفات

| الملف | الغرض |
|---|---|
| `ENV.md` | كل متغيرات البيئة |
| `build-bundle.ps1` | يبني `efbundle.exe` لتطبيق الـ Migrations بدون SDK على السيرفر |
| `sql/00-group4-legacy-review.sql` | معاينة معرّفات حسابات الموقع وإحالات سطور البيع القديمة قبل ترحيل المجموعة 4 |
| `sql/01-app-login.sql` | حساب التشغيل وحظر تعديل وحذف `ActivityLogs` و`StockMovements` و`SupplierEntries` و`CustomerEntries` |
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
