# متغيرات البيئة في الإنتاج

كل إعداد يُقرأ من الـ Configuration، وفي الإنتاج يُمرَّر كمتغير بيئة. الصيغة: كل `:` في اسم الإعداد تصبح `__` (شرطتان سفليتان).
مثال: ‏`Jwt:SigningKey` ← `Jwt__SigningKey`، وعناصر القوائم بأرقام: `Cors__AllowedOrigins__0`.

قواعد لا تتغير:

- لا قيمة سرية داخل الكود ولا داخل أي ملف في المستودع، ولا في `appsettings*.json`.
- محلياً تُحفظ الأسرار بـ `dotnet user-secrets`، وفي الإنتاج بمتغيرات البيئة (أو مخزن أسرار الاستضافة).
- لا يُسجَّل أي سر في السجلات، ولا يُرسَل في Query String.
- حساب قاعدة البيانات في الإنتاج حساب SQL بصلاحيات أدنى، وليس Windows Authentication (انظر `sql/01-app-login.sql`).

## بيئة التشغيل

| المتغير | مطلوب | القيمة |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | نعم | `Production`. في غيرها يعمل Swagger والـ Migrations التلقائية |
| `ASPNETCORE_URLS` | حسب الاستضافة | العنوان الذي يستمع عليه التطبيق خلف الـ reverse proxy |
| `AllowedHosts` | موصى به | دومين الـ API بدل `*` الموجودة في `appsettings.json` |

## قاعدة البيانات

| المتغير | مطلوب | ملاحظات |
|---|---|---|
| `ConnectionStrings__Default` | نعم | حساب التشغيل (صلاحيات DML فقط). `Encrypt=True`، ولا `MultipleActiveResultSets` إطلاقاً (يرفضه التطبيق عند الإقلاع) |
| `SalesPdf__License` | حسب الترخيص | نوع ترخيص QuestPDF لإخراج الفواتير والقائمة. القيمة الافتراضية `Community`. اضبطها حسب ترخيص بيئة النشر. |

الـ Migrations لا تعمل تلقائياً في الإنتاج. تُطبَّق بالـ Bundle وبحساب منفصل يملك صلاحية تعديل الجداول (انظر `RUNBOOK.md`).

## التوكنات (`Jwt`)

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Jwt__SigningKey` | نعم | بلا | 32 حرفاً على الأقل، عشوائي، سري. تغييره يبطل توكنات الدخول الحالية (مدتها 30 دقيقة) فيعيد المستخدمون الدخول أو التجديد |
| `Jwt__Issuer` | لا | `Elmahata` | |
| `Jwt__Audience` | لا | `Elmahata.Clients` | |
| `Jwt__RefreshTokenDays` | لا | `14` | من 1 إلى 365 |

توليد مفتاح (PowerShell):

```powershell
$b = New-Object byte[] 48
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
[Convert]::ToBase64String($b)
```

## حساب الصاحب (`Seed`)

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Seed__Enabled` | لا | `true` | الـ Seeder يعمل عند كل إقلاع ويضيف الناقص فقط |
| `Seed__Owner__FullName` | عند عدم وجود صاحب | بلا | |
| `Seed__Owner__UserName` | عند عدم وجود صاحب | بلا | |
| `Seed__Owner__Password` | عند عدم وجود صاحب | بلا | سياسة كلمة المرور: 8–128 حرفاً بها حرف ورقم وتختلف عن اسم المستخدم |

بعد إنشاء حساب الصاحب في أول تشغيل، احذف `Seed__Owner__Password` من البيئة. لا حاجة له بعدها.

## الـ API

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Api__MinClientVersion` | لا | `1.0.0` | الأقل إصداراً يأخذ `426`. التغيير يتطلب إعادة تشغيل |

## السجلات (`Logs`)

| المتغير | مطلوب | الافتراضي | ملاحظات |
|---|---|---|---|
| `Logs__Folder` | لا | `logs` | مجلد قابل للكتابة لحساب التشغيل، خارج مجلد النشر يُفضَّل |
| `Logs__RetentionDays` | لا | `30` | 1 أو أكثر |
| `Logs__FileSizeLimitMb` | لا | `100` | حد ملف اليوم، 1 أو أكثر |

## حدود الطلبات (`RateLimits`) لكل IP في الدقيقة

| المتغير | الافتراضي |
|---|---|
| `RateLimits__LoginPerMinute` | `5` |
| `RateLimits__RefreshPerMinute` | `30` |
| `RateLimits__GeneralPerMinute` | `300` |

أجهزة المحل خلف IP واحد تتشارك حد الدخول. يُراجَع الرقم عند التشغيل الفعلي.

## CORS والـ Proxy

| المتغير | مطلوب | ملاحظات |
|---|---|---|
| `Cors__AllowedOrigins__0` | نعم للموقع | أصل الموقع بدون مسار ولا `/` في آخره، مثل `https://example.com`. القائمة الفارغة تمنع كل المتصفحات |
| `Proxy__KnownProxies__0` | عند وجود reverse proxy | عنوان الـ proxy. بدونه لا يُقرأ `X-Forwarded-*` فيظهر عنوان الـ proxy كعنوان كل المستخدمين ويتشاركون الحدود |

الـ Cookie بـ `SameSite=Strict`: الموقع والـ API لازم يكونان على نفس الدومين (أو نفس الموقع).

## ما ليس إعداداً

- مدة حفظ مفاتيح منع التكرار (7 أيام) وتنظيفها اليومي ثابتان في الكود.
- مدة توكن الدخول (30 دقيقة) ثابتة في الكود.
- حدود استيراد Excel (الملف حتى 5 ميجابايت و20,000 صف) ثابتة في الكود، والمجموعة 2 لم تضف أي متغير بيئة.

## Backend readiness B1 - secret storage and publish boundaries

- Configuration in the API uses the ASP.NET Core default sequence: base
  appsettings, environment-specific appsettings, Development user-secrets,
  environment variables, then command-line arguments (later sources override
  earlier ones). Never pass real credentials on a command line.
- The published application carries only the non-secret base appsettings.json;
  supply deployment overrides via the host environment or a managed secret
  store. Store local secrets in the API project's UserSecretsId, not the repo.
  .env files are not automatically loaded by the ASP.NET Core default builder.
- Server-only setting names (never put values in a frontend, public assets,
  diagnostics or source control): ConnectionStrings__Default,
  Jwt__SigningKey, Security__PiiEncryptionKey, Seed__Owner__Password,
  WebCustomerProof__Email__BearerToken, WebCustomerProof__Phone__BearerToken,
  WebContactDelivery__BearerToken. Provider endpoints are configuration, not
  authentication tokens; WebGoogle__ClientId is a public client identifier.
- Never place secret material under wwwroot, including in Development.
  Publish filtering is defense in depth, not a substitute for secure storage.
  Publish to a new empty directory, not on top of a previous release.
- Use the redacted Gitleaks history scan in CI and the synthetic publish-safety
  check. If a real secret is discovered, restrict access and revoke/rotate it
  in its issuer or secret store; do not paste it into a PR or report. Treat
  encryption-key rotation separately to avoid losing access to encrypted data.
- B2 reviews provider startup validation and the operational rotation procedure.
