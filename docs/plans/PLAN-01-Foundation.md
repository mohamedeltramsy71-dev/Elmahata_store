# خطة المجموعة 1 (الأساس) — بناء من جديد

> المشروع: نظام محل إكسسوارات الموبايلات (Desktop كاشير + موقع إلكتروني)
> المستودع الجديد: https://github.com/mohamedeltramsy71-dev/Elmahata_store.git
> المسار المقترح في المستودع: `docs/plans/PLAN-01-Foundation.md`
> المشروع يبدأ من **الصفر** (لا كود سابق). والخطة تدمج الأخطاء التي وقعت في محاولة سابقة محذوفة، فيُبنى الأساس صحيحاً من اليوم الأول.
> **الإصدار 2:** بعد حسم وقت إغلاق المحل (12 منتصف الليل بتوقيت القاهرة) وتأجيل الاستضافة لآخر المشروع.

---

## 0. ابدأ من هنا (للجلسة الأولى)

### 0.1 ما هو المشروع (لجلسة لا تعرفه)

- نظام لمحل إكسسوارات موبايلات (يبيع أيضاً موبايلات وأجهزة جديدة ومستعملة): **برنامج كاشير WPF** على كمبيوتر المحل + **موقع Angular**، بقاعدة بيانات **SQL Server** واحدة وباك إند واحد **ASP.NET Core 8 (Clean Architecture)**.
- مشروع يُباع ويُستخدم فعلياً، فالجودة والأمان أولوية على السرعة.
- يعمل بالإنترنت فقط (لا وضع أوفلاين)، ولا توجد ضريبة قيمة مضافة ولا فواتير إلكترونية.
- فرع واحد الآن ومصمَّم لعدة فروع، وأكثر من كاشير في نفس الوقت.
- المرجع الأعلى للمتطلبات: **وثيقة المتطلبات v4** (PDF). المتطلبات تُنفَّذ في 9 مجموعات: (1) الأساس، (2) المنتجات والمخزون، (3) الموردين والمشتريات، (4) العملاء والمبيعات، (5) الدفع والخزنة والمصاريف والموظفين، (6) الخصومات والعروض والقسايم، (7) الشحن، (8) شركات الخدمات، (9) الموقع. **هذه الخطة للمجموعة 1 فقط.**
- لغة التعامل: العربية في الشرح والتوثيق، والإنجليزية في الكود والأسماء.

### 0.2 تحقق من جهازك قبل البدء

| البند | طريقة التحقق | المطلوب |
|---|---|---|
| Git | `git --version` | أي نسخة حديثة |
| .NET SDK | `dotnet --list-sdks` | يظهر **8.0.421** (لو غير موجود، ركّبه) |
| SQL Server Express | خدمة `SQL Server (SQLEXPRESS)` تعمل، وتتصل بها بـ SSMS أو أي أداة | السيرفر المحلي `.\SQLEXPRESS` |
| الوصول للريبو | `git ls-remote https://github.com/mohamedeltramsy71-dev/Elmahata_store.git` | يرجع بدون خطأ |
| محرر الكود | Visual Studio 2022 أو VS Code أو Rider | أي واحد |

### 0.3 تجهيز الريبو (مرة واحدة، قبل الجلسة)

1. `git clone` للريبو الجديد.
2. أنشئ فولدرات: `docs/plans` و`docs/erd`.
3. ضع الملفات: هذه الخطة في `docs/plans/`، و`ERD-01-Foundation.md` في `docs/erd/`، ووثيقة المتطلبات `v4.pdf` في `docs/`.
4. `git add . && git commit -m "docs: add plan, erd and requirements" && git push`.

> لا تُنشئ أي كود بنفسك. الكود كله يبدأ من المرحلة 0 في هذه الخطة.

### 0.4 ما تُرفقه في الجلسة الأولى

- هذا الملف `PLAN-01-Foundation.md`
- `ERD-01-Foundation.md`
- وثيقة المتطلبات `v4.pdf`

### 0.5 أول رسالة تكتبها في الجلسة (انسخها)

```
أنا محمد. هبدأ بناء مشروع نظام محل إكسسوارات الموبايلات من الصفر في الريبو:
https://github.com/mohamedeltramsy71-dev/Elmahata_store.git

المرفقات: خطة المجموعة 1 (PLAN-01-Foundation.md) + ERD-01 + وثيقة المتطلبات v4.

اتبع الخطة حرفياً وبالترتيب، خطوة واحدة في كل مرة، وانتظر تأكيدي قبل الخطوة التالية.
ابدأ بالمرحلة 0 الخطوة 0.1 فقط: اكتب لي الملفات كاملة (Drop-in) مع الأوامر اللازمة.
بعد ما أشغّل البناء وأرسل لك الناتج نصحح ملفاً بملف.
لا تضف أي شيء خارج الخطة، وأي قرار غير محسوم اسألني عنه قبل التنفيذ.
الرد بالعربي، والكود والأسماء بالإنجليزي.
```

### 0.6 القرارات النهائية

| البند | القرار |
|---|---|
| الـ SDK وصيغة الحل | **8.0.421** و`.sln` + `global.json` |
| قاعدة الاختبارات | `Elmahata_Test` على SQLEXPRESS المحلي، وحاوية SQL Server في CI |
| إغلاق المحل | **12 منتصف الليل بتوقيت القاهرة** ← `BusinessDayStartHour = 0` (اليوم التجاري = اليوم التقويمي، ويُراجَع لو تغيّر وقت الإغلاق) |
| الاستضافة | **تُحدَّد في النهاية**، وتُحسم قبل الخطوة 7.3 فقط، ولا تؤثر على بقية الخطوات |
| أسلوب العمل | خطوة بخطوة بتأكيدك، وتصحيح ملفاً بملف من ناتج البناء، وملفات كاملة |

**افتراضات تُطبَّق ما لم تغيّرها في أول رسالة:** بادئة الأسماء `Elmahata.*`، وApplication يعتمد على EF Core (بدون Repositories)، والـ Idempotency داخل المجموعة 1 (خطوة 4.6)، ومكتبة التحقق Shouldly، وفرع `main` محمي مع Pull Request لكل مرحلة.

---

## 1. الهدف وتعريف الانتهاء

بناء أساس الـ Backend (ASP.NET Core 8) بحيث تُبنى فوقه المجموعات 2 إلى 9 **بدون العودة لتعديله**: هوية وصلاحيات وفروع وكاشير وورديات وسجل نشاط وطباعة وإعدادات وترقيم، مع بنية الإنتاج الأساسية (اختبارات، CI، أخطاء، Logging، أمان، إصدار API، عزل الفروع).

**تعريف الانتهاء (Definition of Done):**
- `dotnet build` بدون Warnings (والـ Warnings تُعامَل كأخطاء).
- كل الاختبارات تنجح محلياً وفي GitHub Actions.
- الاختبار المعماري يمنع كسر الطبقات.
- كل Endpoint محمي بصلاحية أو معلَّم صراحة بـ `[AllowAnonymous]` (باختبار آلي).
- تحديث `docs/PROJECT-STATE.md` و`docs/erd/ERD-01-Foundation.md`.
- commit مستقل لكل خطوة، مرفوع على الريبو.
- بيئة إنتاج قابلة للنشر بدون تدخل يدوي غير موثَّق (القسم 9، المرحلة 7).

---

## 2. طريقة العمل (من الأخطاء السابقة)

| القاعدة | السبب |
|---|---|
| خطوة واحدة في كل مرة، وتأكيدك قبل التالية | تفضيلك، وتجنّب تراكم الأخطاء |
| تصحيحات ملف بملف **بناءً على ناتج البناء** (`dotnet build`/`test`) | تفضيلك |
| كل ملف يُسلَّم **كاملاً** (Drop-in) لا Diff | تفضيلك |
| الخطة هي المصدر الوحيد للخطوات | تعليمات متضاربة سابقاً سببت أخطاء (using مكرر) |
| لا commit قبل بناء نظيف واختبارات خضراء | |
| كل خطأ يُكتشف يُضاف له اختبار يمنع رجوعه | |

---

## 3. البيئة والأدوات

| البند | القرار |
|---|---|
| الـ SDK | **8.0.421** مثبّت في `global.json` (`rollForward: latestPatch`) |
| الإطار | `net8.0`، `C# 12`، `Nullable` و`ImplicitUsings` |
| صيغة الحل | **`.sln` التقليدي** (قرارك السابق) |
| أداة EF | `dotnet-ef 8.0.x` مثبّتة في `.config/dotnet-tools.json` (لا نسخة عامة) |
| قاعدة التطوير | SQL Server **Express** المحلي، بدون MARS |
| قاعدة الاختبارات | `Elmahata_Test` على SQLEXPRESS المحلي، وحاوية SQL Server في CI |
| الأسرار | `dotnet user-secrets` محلياً، ومتغيرات بيئة في الإنتاج، ولا شيء في الكود |
| البناء الصارم | `TreatWarningsAsErrors`، و`AnalysisLevel` الأحدث، و`.editorconfig` |
| إدارة الحزم | `Directory.Packages.props` (Central Package Management) لتوحيد النسخ |

**الحزم المعتمدة:** `Microsoft.EntityFrameworkCore.SqlServer` و`.Design` (8.0.x)، `Microsoft.AspNetCore.Authentication.JwtBearer` (8.0.x)، `Serilog.AspNetCore` و`Serilog.Sinks.File`، `Swashbuckle.AspNetCore` (للتطوير)، `xUnit`، `NSubstitute`، `Shouldly`، `Respawn`، `NetArchTest.Rules`، `Microsoft.AspNetCore.Mvc.Testing`.

**قاعدة التراخيص (المشروع سيُباع):** تُراجَع رخصة أي حزمة قبل إضافتها. **لا تُستخدم** الإصدارات الحديثة من `FluentAssertions` و`AutoMapper` و`MediatR` (تراخيص تجارية)، ولا `EPPlus`. الحلول: `Shouldly` للتحقق، والتحويل بين الكيانات والـ DTOs يدوي.

---

## 4. هيكل المستودع

```
Elmahata_store/
├── .github/workflows/ci.yml
├── .config/dotnet-tools.json
├── global.json
├── .gitignore
├── .editorconfig
├── README.md
├── docs/
│   ├── plans/            ← هذه الخطة وما بعدها
│   ├── erd/              ← ERD-01 … ERD-09
│   ├── adr/              ← قرارات معمارية (ملف قصير لكل قرار)
│   ├── deploy/           ← ENV.md وسكريبتات النشر والنسخ الاحتياطي
│   └── PROJECT-STATE.md  ← يُحدَّث بعد كل مرحلة
├── backend/
│   ├── Elmahata.sln
│   ├── Directory.Build.props
│   ├── Directory.Packages.props
│   ├── src/
│   │   ├── Elmahata.Domain/
│   │   ├── Elmahata.Application/
│   │   ├── Elmahata.Infrastructure/
│   │   └── Elmahata.API/
│   └── tests/
│       ├── Elmahata.UnitTests/
│       ├── Elmahata.IntegrationTests/
│       └── Elmahata.ArchitectureTests/
├── desktop/              ← WPF (لاحقاً)
└── frontend/             ← Angular للموقع (لاحقاً)
```

> بادئة الأسماء `Elmahata.` مطابقة لاسم الريبو (القرار 1 في القسم 12).

---

## 5. قواعد المعمارية (تُفرض باختبار معماري)

| الطبقة | المسؤولية | تعتمد على | لا تحتوي |
|---|---|---|---|
| **Domain** | الكيانات والـ Enums والقواعد الصرفة (`Money`، حساب عجز الوردية، قفل الحساب) | لا شيء (بلا باكدجات) | EF، ASP.NET، تخزين |
| **Application** | الخدمات (Use Cases) والـ DTOs والواجهات و`Result` | Domain + حزمة EF Core (للاستعلام عبر `IAppDbContext`) | Controllers، أي كود خاص بمزوّد SQL، JWT، التجزئة |
| **Infrastructure** | `AppDbContext` والإعدادات والـ Migrations والـ Seed والأمان (التجزئة وJWT) والـ SQL الخاص بالمزوّد (الترقيم) | Application | منطق الأعمال |
| **API** | Controllers وMiddleware وتسجيل الخدمات والإعداد | Application + Infrastructure | منطق أعمال، استخدام `AppDbContext` مباشرة |

**قواعد إضافية:**
1. الخدمات في Application تتعامل مع `IAppDbContext` (DbSets + `SaveChangesAsync` + `Database`)، ولا Repositories.
2. الـ API لا يُرجع كياناً أبداً، بل DTOs.
3. الأخطاء المتوقعة بـ `Result<T>` وأكواد ثابتة (`ErrorCodes`)، والاستثناءات للحالات غير المتوقعة فقط.
4. **الوقت:** لا `DateTime.UtcNow` إلا داخل `SystemClock`، والباقي عبر `IClock`.
5. **الفلوس:** لا `Math.Round` إلا داخل `Money`.
6. **الحذف:** Soft Delete للجداول الرئيسية **ما عدا `Users`** (يُعطَّل).
7. **العزل:** كل كيان تشغيلي يطبّق `IBranchOwned`، والفلتر العام يعزل الفروع.
8. **السجل:** كل عملية حساسة تكتب `ActivityLogs` **في نفس `SaveChanges`**.
9. **الصلاحيات:** تُقرأ من القاعدة في كل طلب (فتسري فوراً)، ويُفحص `MustChangePassword` قبلها.
10. أسماء الصلاحيات: `Module.Action` (مثل `Shifts.Close`)، والكتالوج مصدر الحقيقة الوحيد.

---

## 6. نموذج البيانات

المرجع: `docs/erd/ERD-01-Foundation.md` (الإصدار 4، **20 جدولاً** بما فيها `IdempotencyKeys`). والتالي ملخص ما يضيفه التنفيذ فوقه:

| التعديل | التفاصيل |
|---|---|
| جدول `IdempotencyKeys` (رقم 20، مُعرَّف في ERD-01 القسم 4.20) | `Id`، `UserId`، `Key` (فريد مع المستخدم)، `Method`، `Path`، `RequestHash`، `StatusCode`، `ResponseBody`، `CreatedAtUtc`، `ExpiresAtUtc`. لمنع تكرار العمليات المالية عند إعادة المحاولة (القسم 9، الخطوة 4.6) |
| إعدادات جديدة في `AppSettings` | `BusinessDayStartHour` (الافتراضي 0)، ويُقرأ الحد الأدنى لنسخة العميل `MinClientVersion` من إعدادات الخادم |
| `IBranchOwned` | المرشَّحة: `Terminal`، `Shift`، `PrintProfile` (والأبناء عبر الأب)، `ActivityLog` (`BranchId` اختياري) |
| `AppSettings` | فلتر خاص: `BranchId` فارغ (عام) **أو** يطابق فرع المستخدم |
| `DocumentSequences` | بلا فلتر، والخدمة تستلم `branchId` صراحة (وتتحقق منه المنادية) |
| `Users` و`Roles` و`Permissions` و`RefreshTokens` و`CustomerAccounts` | بلا فلتر فروع (إدارتها للصاحب) |

**جدول الاتفاقيات لكل جدول:**

| الجدول | Auditable | Soft Delete | عزل الفرع |
|---|---|---|---|
| Branches | نعم | لا (`IsActive`) | لا |
| Users | نعم | **لا** (`IsActive`) | لا |
| Roles / Permissions / RolePermissions / UserRoles / UserPermissions | لا | لا | لا |
| RefreshTokens / CustomerPasswordResets | لا | لا | لا |
| CustomerAccounts | نعم | نعم | لا |
| Terminals | نعم | لا (`IsActive`) | نعم |
| Shifts | نعم | لا (لا حذف) | نعم |
| ActivityLogs | لا (إضافة فقط) | لا | عبر `BranchId` الاختياري (الصاحب فقط يقرأ) |
| PrintProfiles | نعم | لا | نعم |
| BarcodeLabelSettings / ReceiptSettings / TerminalPrinters | لا | لا | عبر الأب |
| AppSettings | لا | لا | فلتر خاص |
| DocumentSequences | لا | لا | لا (صراحة) |
| IdempotencyKeys | لا | لا | لا (المستخدم) |

---

## 7. الـ Endpoints (كلها تحت `/api/v1`)

| المجال | المسارات | الصلاحية |
|---|---|---|
| المصادقة | `POST auth/login`، `auth/refresh`، `auth/logout`، `auth/change-password`، `GET auth/me` | بدون (ما عدا الأخيرين: دخول) |
| التطبيق | `GET app/info` (نسخة الخادم والحد الأدنى للعميل)، `GET /health` | بدون |
| الموظفون | `GET/POST users`، `GET/PUT users/{id}`، `POST users/{id}/activate`، `…/deactivate`، `…/reset-password`، `PUT users/{id}/permissions`، `GET permissions` | `Users.Manage` (صاحب) |
| الأدوار | `GET/POST roles`، `GET/PUT/DELETE roles/{id}` | `Users.Manage` |
| الفروع | `GET branches`، `GET/PUT branches/{id}`، **`POST branches`** (جديد، يزرع القوالب والإعدادات والتسلسلات) | `Settings.*` |
| الأجهزة | `GET terminals`، `GET terminals/current?machineKey=`، `POST terminals`، `PUT terminals/{id}` | `Terminals.*` / `Shifts.Open` |
| الورديات | `POST shifts/open`، `GET shifts/current`، `POST shifts/{id}/close`، `GET shifts`، `GET shifts/{id}` | `Shifts.*` |
| الطباعة | `GET/POST print-profiles`، `GET/PUT/DELETE print-profiles/{id}`، `POST …/set-default`، `PUT/DELETE …/logo`، `GET/PUT terminals/{id}/printers`، `GET terminals/{id}/print-config` | `Settings.*` / `Printing.Use` |
| الإعدادات | `GET/PUT settings` | `Settings.*` |
| السجل | `GET activity-logs`، `GET activity-logs/{id}` | `ActivityLogs.View` (صاحب) |

الإجمالي المتوقع: **≈ 50 endpoint** (47 السابقة + `app/info` + إنشاء فرع + `health` بصيغته الجديدة).

---

## 8. الأخطاء التي وقعت وقواعد منعها

الأصل: **(أ)** حدث فعلاً أثناء البناء السابق (من ملف الحالة)، **(ب)** اكتُشف في المراجعة (لم يُرَ في الكود).

| # | الخطأ | الأصل | القاعدة التي تمنعه | أين تُفرض |
|---|---|---|---|---|
| 1 | Soft Delete على `User` مع علاقات إجبارية → تحذيرات Query Filter، وإخفاء ورديات وحركات مالية | أ | المستخدم لا يُحذف، يُعطَّل. وأي كيان بفلتر حذف يتوافق فلتر تابعيه | اختبار تحميل يفشل لو ظهر تحذير Query Filter، و`TreatWarningsAsErrors` |
| 2 | تحذير `Failed to determine the https port` | أ | `UseHttpsRedirection` خارج التطوير فقط، وملف `launchSettings` بالمنفذين | إعداد البداية (الخطوة 4.4) |
| 3 | `Savepoints are disabled because MARS is enabled` | أ | **لا MARS** في سلسلة الاتصال | اختبار يقرأ سلسلة الاتصال ويفشل لو وُجد MARS |
| 4 | `dotnet-ef` v10 مع مشروع net8 | أ | الأداة مثبّتة محلياً بالنسخة 8 | `.config/dotnet-tools.json` |
| 5 | فلاتر التاريخ تتحوّل لتوقيت الجهاز (`Z` ← Local) | أ | كل `DateTime` داخل الـ API يُقرأ ويُكتب UTC عبر Converter وModel Binder مركزيين | اختبار تكامل بفلتر تاريخ حول الحدود |
| 6 | الـ Seeder يعيد منح صلاحيات Cashier كل تشغيل | أ | الـ Seed **تراكمي وقابل للإعادة** ويمنح الجديد فقط، وفي معاملة واحدة | اختبار يشغّل الـ Seeder مرتين ويقارن |
| 7 | `using` مكرر وتعليمات متضاربة | أ | الخطة مصدر وحيد، وWarnings = أخطاء | البناء |
| 8 | الاختبارات سكريبتات PowerShell خارج الريبو، بلا CI | ب | الاختبارات في المستودع من الخطوة الأولى، وCI على كل Push | CI |
| 9 | الخدمات في Infrastructure، وApplication شبه فارغ | ب | الخدمات في Application عبر `IAppDbContext` | الاختبار المعماري |
| 10 | عزل الفروع ناقص (الأجهزة والورديات) | ب | `IBranchOwned` + Global Filter + كتابة الفرع تلقائياً | اختبارات العزل بفرعين |
| 11 | لا خدمة وقت، ولا «اليوم التجاري» بتوقيت القاهرة | ب | `IClock` و`IBusinessCalendar` | اختبار يمنع `DateTime.UtcNow` خارج `SystemClock` |
| 12 | لا سياسة للتقريب | ب | `Money` فقط | اختبار يمنع `Math.Round` خارجه |
| 13 | لا إصدار API، ولا حد أدنى لنسخة العميل (الكاشير يُنسخ بفلاشة) | ب | `/api/v1` + `X-Client-Version` + 426 | اختبار تكامل |
| 14 | لا معالج أخطاء عام ولا Logging | ب | `IExceptionHandler` + `ProblemDetails` + Serilog + Correlation Id | اختبار: خطأ داخلي يرجع 500 بدون تفاصيل |
| 15 | لا Rate Limiting على IP، ولا CORS/HSTS | ب | محدّدات المعدل وCORS بقائمة بيضاء وترويسات الأمان (مع Forwarded Headers خلف Proxy) | اختبار تجاوز الحد = 429 |
| 16 | حقول التتبع (`CreatedById`…) غير مضمونة التعبئة | ب | `SaveChangesInterceptor` مركزي | اختبار: كل كيان Auditable يُملأ تلقائياً |
| 17 | الـ Migrations والـ Seed تلقائيان في التطوير فقط | ب | Migration Bundle للإنتاج، وSeed للصاحب مرة واحدة من البيئة، ويفشل الإقلاع لو غابت الأسرار خارج التطوير | تجربة نشر على قاعدة فارغة (الخطوة 7.3) |
| 18 | حماية `ActivityLogs` على مستوى التطبيق فقط، ولا نسخ احتياطي | ب | `DENY UPDATE/DELETE` لحساب التطبيق، ونسخ يومي واسترجاع مجرَّب | سكريبتات `docs/deploy` + تجربة الاسترجاع |
| 19 | ملف `.slnx` بلا `global.json` ولا CI | ب | `.sln` + `global.json` | CI على جهاز نظيف |
| 20 | بيانات اختبار وأكواد مؤقتة (`_debug`) بقيت في القاعدة | أ/ب | قاعدة اختبار منفصلة تُفرَّغ بـ Respawn، وحارس يرفض التشغيل لو الاسم لا ينتهي بـ `_Test`، ولا أكواد مؤقتة تُرفع | الحارس في الـ Fixture + مراجعة قبل الـ commit |
| 21 | لا endpoint لإنشاء فرع (فلا تُزرع قوالبه وإعداداته) | أ | `POST branches` مع الزرع ضمن المجموعة | اختبار فرع جديد = قوالب وإعدادات وتسلسلات |
| 22 | كتالوج الصلاحيات نما بالتدريج (89 ثم +4) | أ | كتالوج كامل من البداية، واختبار يطابقه مع الـ `[HasPermission]` | اختبار: كل كود مستخدم موجود في الكتالوج، وكل Endpoint محمي |
| 23 | حاسبة النقدية المؤقتة (`ExpectedCash = الرصيد الافتتاحي`) | أ | تبقى مؤقتة **بوضوح** (`ADR` + اختبار) حتى المجموعتين 4 و5 | `ADR` وبند في `PROJECT-STATE` |
| 24 | سلسلة اتصال بـ Windows Authentication فقط | ب | دعم SQL Auth عبر متغيرات البيئة للإنتاج | `docs/deploy/ENV.md` |
| 25 | أسرار قد تُرفع بالخطأ | ب | `.gitignore` صارم، وفحص أسرار في CI | CI |
| 26 | توثيق الحالة يدوي ومتأخر | أ | تحديث `PROJECT-STATE.md` في آخر كل مرحلة كجزء من التعريف | قائمة الإغلاق |
| 27 | كود غير مستخدم (`ListRolesAsync`) | أ | لا يُكتب كود لما لم يُطلب | مراجعة قبل الإغلاق |

---

## 9. المراحل والخطوات

كل خطوة: بناء نظيف + اختبارات خضراء + commit مستقل. التقدير تقريبي بأيام عمل بدوام جزئي.

### المرحلة 0 — تأسيس المستودع (≈ يوم)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 0.1 | ملفات الجذر | `.gitignore`، `.editorconfig`، `global.json` (8.0.421)، `.config/dotnet-tools.json` (`dotnet-ef 8.0.x`)، `README.md` | `dotnet --version` = 8.0.421 | `chore: repo root files` |
| 0.2 | الحل والمشاريع | `Elmahata.sln`، 4 مشاريع `src` و3 `tests`، `Directory.Build.props` (صارم)، `Directory.Packages.props`، المراجع بحسب القسم 5 | `dotnet build` نظيف على نسخة جديدة من الريبو | `chore: solution and projects` |
| 0.3 | CI | GitHub Actions: استعادة، بناء، اختبارات، فحص الأسرار، فحص الباكدجات المصابة، حاوية SQL Server | علامة خضراء | `ci: build and test workflow` |
| 0.4 | التوثيق الأولي | نقل `ERD-01` (v3) والخطط إلى `docs/`، وإنشاء `PROJECT-STATE.md` و`adr/` وأول ADRs (`.sln`، Application ← EF، قاعدة الاختبار، إصدار الـ API يدوي) | — | `docs: initial documentation` |

### المرحلة 1 — اللبنات الأساسية بدون قاعدة بيانات (≈ 1–2 يوم)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 1.1 | Domain الأساسي | `AuditableEntity`، `ISoftDelete`، `IBranchOwned`، **`Money`** (`Round2`، `Round4`، نسبة وخصم، `AwayFromZero`) | اختبارات وحدات للتقريب (حدود 0.005 والسالب) | `feat(domain): base types and money` |
| 1.2 | Application الأساسي | `Result<T>` و`ErrorCodes` و`PagedResult<T>`، والواجهات: `IAppDbContext`، `IClock`، `ICurrentUser`، `IBusinessCalendar` | بناء نظيف | `feat(application): core abstractions` |
| 1.3 | الوقت | `SystemClock` (الوحيد المسموح بـ `UtcNow`)، و`FakeClock` للاختبارات، و`BusinessCalendar` (توقيت القاهرة، معرّف `Africa/Cairo` مع بديل `Egypt Standard Time`، بداية اليوم التجاري، حدود اليوم والأسبوع والشهر والسنة بالـ UTC) | اختبارات حول أيام التوقيت الصيفي (تُحسب من `TimeZoneInfo` لا من تواريخ مكتوبة يدوياً) وساعة بداية مختلفة عن 0 | `feat: clock and business calendar` |
| 1.4 | الاختبار المعماري | قواعد الطبقات (القسم 5) + منع `DateTime.UtcNow` و`Math.Round` خارج مكانيهما | ينجح على الهيكل الحالي | `test: architecture rules` |

### المرحلة 2 — الكيانات والقاعدة (≈ 2–3 أيام)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 2.1 | الكيانات والـ Enums | الجداول العشرون، مع القواعد الصرفة داخل الكيانات: قفل الحساب بعد 5 محاولات (15 دقيقة)، `Shift.Close` وحساب العجز، `RefreshToken.Revoke/IsActive` | اختبارات وحدات للقواعد | `feat(domain): entities and rules` |
| 2.2 | `AppDbContext` | ينفّذ `IAppDbContext`، و19+1 `Configuration` (Fluent API)، والفلاتر العامة (حذف منطقي + فرع في **فلتر واحد** لكل كيان لأن EF Core 8 يسمح بفلتر واحد)، والقيود المفلترة (وردية مفتوحة لكل كاشير ولكل جهاز، قالب افتراضي، فرع رئيسي واحد، `CHECK` للـ RefreshTokens واللوجو) | بناء نظيف بدون تحذيرات Query Filter | `feat(infra): dbcontext and configurations` |
| 2.3 | Interceptors | `AuditInterceptor` (تعبئة `Created/Updated` و`BranchId` من `IClock` و`ICurrentUser`)، وحارس الإضافة فقط (`ActivityLogs`)، وحارس الورديات المغلقة | اختبار لكل حارس | `feat(infra): save changes interceptors` |
| 2.4 | الـ Migration | `InitialFoundation` (بدون MARS) وفحص سكريبت SQL الناتج | الاختبار يرفض سلسلة اتصال فيها MARS | `feat(infra): initial migration` |
| 2.5 | تجهيز الاختبارات | `Elmahata_Test` + Respawn + **حارس الاسم `_Test`** + `WebApplicationFactory` | قاعدة تُفرَّغ بين الاختبارات | `test: integration fixture` |
| 2.6 | الـ Seeder | تراكمي وقابل للإعادة في معاملة واحدة: الفرع الرئيسي، **كتالوج الصلاحيات الكامل**، أدوار الصاحب (Desktop وWeb) وقالب `Cashier`، قوالب الطباعة (إيصال 80 مم، وملصق 32×25)، إعدادات عامة (`Currency=EGP`، `TaxEnabled=false`، `TaxRate=0`، `BusinessDayStartHour=0`)، والصاحب من الإعدادات (يفشل الإقلاع خارج التطوير لو غابت) | تشغيله مرتين = نفس النتيجة، وCashier لا يستعيد صلاحية سُحبت | `feat(infra): idempotent seeder` |

### المرحلة 3 — الأمان والمصادقة (≈ 2 يوم)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 3.1 | التجزئة وJWT | `Pbkdf2PasswordHasher` (SHA-256، 600,000 تكرار، مقارنة ثابتة الزمن)، `PasswordPolicy`، `JwtTokenService` (30 دقيقة)، والتحقق من الإعدادات عند الإقلاع (مفتاح ≥ 32 حرفاً) | اختبارات وحدات | `feat: password hashing and jwt` |
| 3.2 | `AuthService` | دخول، `refresh` بـ Rotation وكشف إعادة الاستخدام، `logout`، تغيير كلمة المرور (يلغي الجلسات)، القفل، وتسوية زمن الرد لاسم غير موجود | اختبارات تكامل (القائمة في القسم 10) | `feat(application): auth service` |
| 3.3 | الصلاحيات | `PermissionService` (دور + Allow − Deny من القاعدة)، `[HasPermission]` وPolicy Provider وHandler، وبوابة `MustChangePassword` | اختبار: سحب صلاحية يسري فوراً | `feat(api): permission policies` |
| 3.4 | `AuthController` | المسارات تحت `/api/v1/auth` | اختبارات تكامل | `feat(api): auth endpoints` |

### المرحلة 4 — البنية المشتركة للـ API (≈ 2 يوم)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 4.1 | الإصدار | `ApiControllerBase` بمسار `api/v1/[controller]`، و`GET app/info`، وMiddleware فحص `X-Client-Version` (426 لو أقل من الحد الأدنى) | اختبار تكامل | `feat(api): versioning and client gate` |
| 4.2 | الأخطاء | `IExceptionHandler` و`ProblemDetails` بلا تفاصيل داخلية، وتحويل `Result` إلى HTTP، وشكل موحّد لأخطاء الحقول، وCorrelation Id في الرد | خطأ داخلي = 500 نظيف | `feat(api): global exception handling` |
| 4.3 | Logging | Serilog بملفات يومية، يمنع تسجيل كلمات المرور والتوكنات و`Query String` | اختبار لا يظهر سر في السجل | `feat(api): serilog` |
| 4.4 | الأمان | Rate Limiting لكل IP (الدخول 5/دقيقة، `refresh` 30/دقيقة، عام 300/دقيقة)، CORS بقائمة بيضاء، HSTS وترويسات الأمان، `UseForwardedHeaders` (لو خلف Proxy) بإعداد `KnownProxies`، و`UseHttpsRedirection` خارج التطوير فقط | تجاوز الحد = 429 | `feat(api): rate limiting, cors, security headers` |
| 4.5 | التواريخ والفحص | Converter وModel Binder مركزيان لـ UTC، و`/health` يفحص القاعدة، وSwagger للتطوير فقط | فلتر تاريخ حول الحدود صحيح | `feat(api): utc handling and health` |
| 4.6 | Idempotency | جدول `IdempotencyKeys` وفلتر `[Idempotent]`: نفس المفتاح مع نفس الطلب يرجع الرد الأول بلا تنفيذ ثانٍ، ومع طلب مختلف = 422 | اختبار إعادة المحاولة | `feat: idempotency infrastructure` |

### المرحلة 5 — الإدارة والورديات (≈ 3–4 أيام)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 5.1 | سجل النشاط | `IActivityLogger` (نفس `SaveChanges`)، و`GET activity-logs` بالفلاتر وحد `pageSize` 100 | اختبارات (بدون أسرار في السجل) | `feat: activity log` |
| 5.2 | الموظفون | إنشاء وتعديل وتفعيل وتعطيل (يلغي الجلسات)، وإعادة كلمة مرور مؤقتة، وتخصيص الصلاحيات (Allow/Deny)، وقواعد: لا Owner من الـ API، لا تعطيل الصاحب، لا منح صلاحية صاحب فقط | القائمة في القسم 10 | `feat: user management` |
| 5.3 | الأدوار | CRUD، وأدوار الصاحب مخفية ومقفولة، ودور النظام مقفول، ولا حذف لدور معيَّن | اختبارات | `feat: role management` |
| 5.4 | الفروع | عرض وتعديل، و**إنشاء فرع** مع زرع القوالب والإعدادات والتسلسلات | اختبار فرع جديد | `feat: branches` |
| 5.5 | الأجهزة والورديات | تسجيل الجهاز بـ `MachineKey`، فتح الوردية، الحالية، الإغلاق بجرد (عجز/زيادة)، القوائم، `IShiftCashCalculator` بتنفيذ **مؤقت** موثَّق، و`GetOpenShiftIdAsync` | القائمة في القسم 10 | `feat: terminals and shifts` |

### المرحلة 6 — الطباعة والإعدادات والترقيم (≈ 2 يوم)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 6.1 | قوالب الطباعة | قوالب الملصق والإيصال (من شاشة الإعدادات في البرنامج القديم)، افتراضي واحد لكل (فرع، نوع)، ولوجو (PNG/JPEG ≤ 200KB)، وحماية الحذف | اختبارات | `feat: print profiles` |
| 6.2 | طابعات الجهاز | `GET/PUT terminals/{id}/printers` و`print-config` | اختبارات | `feat: terminal printers` |
| 6.3 | الإعدادات | `AppSettings` بمفاتيح مسموحة وتطبيع القيم | اختبارات | `feat: app settings` |
| 6.4 | الترقيم | `DocumentNumberService` (SQL خاص بالمزوّد، في Infrastructure)، ويرفض العمل خارج معاملة | **50 معاملة متوازية = 50 رقماً متتالياً** | `feat: document numbering` |

### المرحلة 7 — الإغلاق وتجهيز الإنتاج (≈ 2 يوم)

| # | الخطوة | المحتوى | التحقق | الـ commit |
|---|---|---|---|---|
| 7.1 | اختبارات العزل | فرعان: كاشير الفرع 2 لا يرى أجهزة أو ورديات أو قوالب الفرع 1، والصاحب يرى الكل | خضراء | `test: branch isolation` |
| 7.2 | اختبارات الجودة الشاملة | كل Endpoint محمي، وأكواد الصلاحيات المستخدمة موجودة في الكتالوج، وحارس MARS، وحارس `_Test` | خضراء | `test: platform quality gates` |
| 7.3 | الإنتاج (بعد تحديد الاستضافة) | `docs/deploy/ENV.md` (كل متغيرات البيئة)، وسكريبت **Migration Bundle**، وحساب SQL بصلاحيات أدنى بدل Windows Auth، و`DENY UPDATE, DELETE` على `ActivityLogs`، ونسخ احتياطي يومي وأسبوعي خارج الجهاز، و**تجربة استرجاع فعلية** | نشر تجريبي على قاعدة فارغة ينجح | `docs(deploy): production runbook` |
| 7.4 | الإغلاق | تحديث `PROJECT-STATE.md` و`ERD-01` (تعديلات القسم 6)، وتنظيف أي كود غير مستخدم، وفحص الباكدجات المصابة، ومراجعة `README` | قائمة تعريف الانتهاء كلها | `docs: foundation complete` |

---

## 10. الاختبارات الأساسية (تُكتب مع كل مرحلة، لا في آخرها)

| المجال | الحالات |
|---|---|
| الدخول والجلسات | دخول بكلمة مؤقتة (`mustChangePassword`)، عملية قبل التغيير = 403، `refresh` ثم إعادة استخدام القديم = 401 وتُلغى كل الجلسات، 5 محاولات فاشلة ثم 423 وفك القفل، تغيير كلمة المرور يلغي الجلسات |
| الصلاحيات | دور + Allow − Deny، صلاحية صاحب فقط لا تُمنح، سحب صلاحية من دور يسري فوراً بنفس التوكن، موظف الموقع لا يأخذ صلاحية Desktop |
| الموظفون | إنشاء، اسم مكرر 409، لا إنشاء Owner، لا تعطيل الصاحب ولا الذات، تعطيل يلغي التوكنات، إعادة تفعيل وكلمة مؤقتة |
| الأدوار | أدوار الصاحب 404، اسم Owner مرفوض، صلاحية نطاق خاطئ 400، حذف دور معيَّن 409، تعديل دور نظام |
| الورديات | وردية واحدة لكل كاشير ولكل جهاز (409)، رصيد سالب أو بثلاث خانات عشرية 400، إغلاق بعجز، إغلاق ثانٍ 409، الكاشير لا يغلق وردية غيره، تعطيل جهاز عليه وردية 409، وردية مغلقة لا تُعدَّل، موظف الموقع لا يفتح وردية |
| الطباعة والإعدادات | قالب افتراضي واحد، ملصق بعرض صفر أو ثلاثة في الصف، إعدادات إيصال على ملصق، لوجو (نوع وحجم)، حذف قالب مستخدم 409، `print-config` للكاشير، تطبيع الإعدادات |
| سجل النشاط | الإضافة فقط، كتابة ذرّية مع العملية، بلا كلمات مرور أو Hashes أو محتوى لوجو، الفلاتر، `pageSize` ≤ 100 |
| الترقيم | 50 معاملة متوازية، رفض خارج معاملة، `Year = 0` يعطي `S-000001` |
| الفروع | فرع جديد بقوالبه، عزل بين فرعين |
| البنية | 426 لنسخة قديمة، 429 عند تجاوز الحد، 500 نظيف، فلتر تاريخ UTC، Idempotency، الـ Seeder مرتين |

---

## 11. لا يوجد كود سابق

تم حذف المحاولة السابقة بالكامل، وكل شيء يُكتب من جديد وفق هذه الخطة. أخطاء المحاولة السابقة محفوظة في القسم 8 كقواعد تمنع تكرارها.

---

## 12. القرارات والأسئلة

كل القرارات موجودة في القسم 0.6. وما كان مفتوحاً أُغلق:

| السؤال | الجواب |
|---|---|
| أين تُستضاف المنظومة؟ | في النهاية، وتُحسم قبل الخطوة 7.3 |
| متى يقفل المحل؟ | 12 منتصف الليل بتوقيت القاهرة (`BusinessDayStartHour = 0`) |

---

## 13. التقدير الإجمالي والمخاطر

| المرحلة | الوقت التقريبي |
|---|---|
| 0 | يوم |
| 1 | 1–2 يوم |
| 2 | 2–3 أيام |
| 3 | 2 يوم |
| 4 | 2 يوم |
| 5 | 3–4 أيام |
| 6 | 2 يوم |
| 7 | 2 يوم |
| **الإجمالي** | **≈ 15–20 يوم عمل** (تقدير تقريبي) |

**مخاطر:**
1. **أكبر مخاطرة الاستعجال:** تأجيل الاختبارات أو الاختبار المعماري للنهاية يعيد الأخطاء السابقة.
2. **الاستضافة تُحدَّد في النهاية:** تُحسم قبل خطوة 7.3 فقط، وقد تغيّر طريقة النسخ الاحتياطي (خاصة على Express).
3. **اتساع النطاق:** كل ما ليس في هذه الخطة يدخل المجموعات اللاحقة.

---

## 14. حزمة السياق لكل جلسة

الجلسة الجديدة لا ترى الكود. في كل جلسة أرسل:

| الملف | متى |
|---|---|
| هذه الخطة + `ERD-01-Foundation.md` + `PROJECT-STATE.md` | دائماً |
| ناتج `dotnet build` و`dotnet test` الأخير | دائماً، خصوصاً عند وجود خطأ |
| الملفات التي ستتعدل في الخطوة (بمساراتها الكاملة) | عند كل خطوة |
| `Directory.Build.props`، `Directory.Packages.props`، `*.csproj` للمشروع المعني | عند إضافة حزم أو مراجع |
| `Program.cs` و`DependencyInjection.cs` | عند أي تسجيل خدمات |

> كلما كان ناتج البناء والاختبار أمام الجلسة، قلّ التخمين، وهذا يناسب طريقتك في التصحيح ملفاً بملف.
