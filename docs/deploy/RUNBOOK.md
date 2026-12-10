# دليل النشر والتشغيل

حالة هذا الدليل: السكريبتات مكتوبة ومجرَّبة محلياً. **لم تُجرَّب على الاستضافة الفعلية** لأنها لم تُحدَّد بعد. البندان المعلَّقان: النشر التجريبي على قاعدة فارغة في الاستضافة، وتجربة الاسترجاع فيها.

## الملفات

| الملف | الغرض |
|---|---|
| `ENV.md` | كل متغيرات البيئة |
| `build-bundle.ps1` | يبني `efbundle.exe` لتطبيق الـ Migrations بدون SDK على السيرفر |
| `sql/01-app-login.sql` | حساب التشغيل بصلاحيات أدنى و`DENY UPDATE, DELETE` على `ActivityLogs` و`StockMovements` |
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
4. شغّل `sql/01-app-login.sql` بحساب مدير القاعدة (التعليمات داخل الملف). يُشغَّل **بعد** الـ Migrations لأن الـ `DENY` يحتاج الجدولين (`ActivityLogs` و`StockMovements`) موجودين.
   في آخره يطبع نتيجة الفحص: يجب أن تكون `CanInsertLog` و`CanInsertMovements` بقيمة 1، و`CanUpdateLog` و`CanDeleteLog` و`CanUpdateMovements` و`CanDeleteMovements` و`CanCreateTables` بقيمة 0. أي قيمة غير ذلك تعني أن الحساب أوسع من اللازم، فأوقف النشر وراجع الملف.
5. اضبط متغيرات `ENV.md` (وفيها `Seed__Owner__*` لأول تشغيل فقط) وشغّل الـ API.
6. تأكد: ‏`/health` يرد `200`، ويمكن الدخول بحساب الصاحب، ثم احذف `Seed__Owner__Password`.
7. شغّل `backup.ps1` يدوياً مرة وتأكد من ظهور الملف على Google Drive.

## التحديث

1. خذ نسخة احتياطية (`backup.ps1 -Kind Daily`) قبل أي Migration.
2. شغّل `efbundle.exe` الجديد، ثم انشر الـ API.
3. الـ `DENY` على `ActivityLogs` و`StockMovements` يبقى، ولا يحتاج إعادة تشغيل.

## النسخ الاحتياطي والاسترجاع

- يومي: كل ليلة، ويُحتفَظ بـ 7 أيام. أسبوعي: كل جمعة، ويُحتفَظ بـ 28 يوماً.
- جدولة `backup.ps1` بـ Task Scheduler على الجهاز الذي يعمل عليه SQL Server.
- `rclone` مثبت وفيه remote اسمه مثلاً `gdrive`، ويُضبط مرة واحدة بـ `rclone config` بحساب Google مخصص للنسخ.
- النسخة غير المجرَّبة ليست نسخة: شغّل `restore-test.ps1` بعد أول نسخة، ثم كل شهر.
