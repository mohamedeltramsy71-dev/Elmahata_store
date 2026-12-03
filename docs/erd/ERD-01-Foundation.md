# ERD — المجموعة 1: الأساس (الهوية، الصلاحيات، الفروع، الكاشير، الورديات، السجل، الطباعة)

> المشروع: نظام محل إكسسوارات الموبايلات (WPF + Angular + ASP.NET Core 8 + SQL Server)
> المرجع: وثيقة المتطلبات v4
> الحالة: **الإصدار 5** — نموذج البيانات كما نُفِّذ في المجموعة 1 (20 جدولاً، و21 في القاعدة مع `__EFMigrationsHistory`). الخطة التنفيذية: `docs/plans/PLAN-01-Foundation.md`. تعديلات الإصدار 5 على الإصدار 4 مجمَّعة في القسم 9.

---

## 0. المستودع وهيكل المشروع

| البند | القيمة |
|---|---|
| المستودع (GitHub) | https://github.com/mohamedeltramsy71-dev/Elmahata_store.git |
| الباك إند | داخل فولدر `backend/` (مشاريع `Elmahata.Domain/Application/Infrastructure/API` وثلاثة مشاريع اختبار) |
| الوثائق | `docs/erd/` (هذا الملف) و`docs/plans/` و`docs/deploy/` (النشر) و`docs/PROJECT-STATE.md` |
| الرفع | أول بأول: commit مستقل لكل خطوة، والهيكل الكامل في `PLAN-01-Foundation.md` (القسم 4) |

---

## 1. نطاق المجموعة

| الداخل في المجموعة | الأكواد في الوثيقة |
|---|---|
| المستخدمون والأدوار والصلاحيات (محل + موقع) | SHP-26، SHP-27، WEB-26 |
| حسابات عملاء الموقع (دخول، جوجل، نسيت كلمة المرور) | WEB-10 |
| الفروع (فرع واحد الآن، ومصمم للتوسع) | SHP-54 |
| أجهزة الكاشير (Terminals) والورديات وجرد الدرج | SHP-41، SHP-53 |
| سجل النشاط وحماية العمليات المالية | SHP-46، SHP-47 |
| إعدادات الباركود والإيصال | SHP-18، SHP-19، SHP-33 |
| ترقيم الفواتير | SHP-48 |
| إعدادات عامة للمحل | عام |

**خارج المجموعة (في مجموعات لاحقة):** العملاء، المنتجات، الفواتير، الخزنة، الشحن، الموقع.

---

## 2. اتفاقيات عامة (تنطبق على كل المجموعات)

| البند | القرار |
|---|---|
| المفاتيح الأساسية | `int IDENTITY` للجداول الصغيرة، و`bigint IDENTITY` للجداول كبيرة الحجم (الفواتير، حركة المخزون، السجل، الورديات) |
| الفلوس | `decimal(18,2)` |
| الكميات | `int` (وسنراجعها في المجموعة 2 لو احتجنا كسوراً) |
| التواريخ | `datetime2` بتوقيت UTC، والعرض بتوقيت Africa/Cairo |
| الـ Enums | `tinyint` في القاعدة، ونص في الـ API |
| الحذف | Soft Delete (`IsDeleted`) للجداول الرئيسية **ما عدا `Users`** (يُعطَّل بـ `IsActive` ولا يُحذف)، مع Query Filter |
| التتبع | `CreatedAtUtc`، `CreatedById`، `UpdatedAtUtc`، `UpdatedById` في **كل** جدول Auditable (`Branches` و`Users` و`CustomerAccounts` و`Terminals` و`Shifts` و`PrintProfiles`)، وتُملأ تلقائياً من الـ Interceptor |
| التزامن | `RowVersion` للجداول الحساسة (الورديات، التسلسلات، المخزون لاحقاً) |
| الفرع | كل جدول تشغيلي يحمل `BranchId` (الفواتير، الورديات، الخزنة، المخزون ...) |
| أسماء الأعمدة | إنجليزي PascalCase، والوصف بالعربي في هذه الوثيقة |

---

## 3. المخطط (ERD)

```mermaid
erDiagram
    Branches ||--o{ Users : "BranchId"
    Branches ||--o{ Terminals : ""
    Branches ||--o{ Shifts : ""
    Branches ||--o{ PrintProfiles : ""
    Branches ||--o{ DocumentSequences : ""
    Branches ||--o{ AppSettings : ""
    Users ||--o{ UserRoles : ""
    Roles ||--o{ UserRoles : ""
    Roles ||--o{ RolePermissions : ""
    Permissions ||--o{ RolePermissions : ""
    Users ||--o{ UserPermissions : "تخصيص لكل مستخدم"
    Permissions ||--o{ UserPermissions : ""
    Users ||--o{ RefreshTokens : ""
    Users ||--o{ IdempotencyKeys : ""
    CustomerAccounts ||--o{ RefreshTokens : ""
    CustomerAccounts ||--o{ CustomerPasswordResets : ""
    Users ||--o{ Shifts : "CashierId"
    Terminals ||--o{ Shifts : ""
    Terminals ||--o{ TerminalPrinters : ""
    PrintProfiles ||--o{ TerminalPrinters : ""
    Users ||--o{ ActivityLogs : ""
    PrintProfiles ||--o| BarcodeLabelSettings : "1:1"
    PrintProfiles ||--o| ReceiptSettings : "1:1"
```

---

## 4. الجداول

### 4.1 `Branches` — الفروع

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Name | nvarchar(100) | لا | فريد |
| Address | nvarchar(300) | نعم | |
| Phone | nvarchar(20) | نعم | |
| IsMain | bit | لا | فرع واحد فقط `IsMain = 1` |
| IsActive | bit | لا | |
| CreatedAtUtc / CreatedById | datetime2 / int | | أعمدة التتبع الأربعة |
| UpdatedAtUtc / UpdatedById | datetime2 / int | نعم | |

**Seed:** فرع واحد باسم «الفرع الرئيسي».

---

### 4.2 `Users` — المستخدمون

حسابات الدخول للعاملين فقط: صاحب المحل، وموظفو المحل، وموظفو الموقع. أما حسابات عملاء الموقع ففي جدول منفصل (4.17).

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| FullName | nvarchar(150) | لا | |
| UserName | nvarchar(50) | لا | فريد، يُخزَّن lower-case |
| Email | nvarchar(256) | نعم | فريد (Filtered: `Email IS NOT NULL`) |
| PhoneNumber | nvarchar(20) | نعم | |
| PasswordHash | nvarchar(500) | نعم | `NULL` لمن دخل بجوجل فقط (PBKDF2) |
| GoogleSubject | nvarchar(100) | نعم | فريد (Filtered) |
| UserType | tinyint | لا | 1=Owner, 2=DesktopStaff, 3=WebStaff |
| BranchId | int FK | نعم | `NULL` = كل الفروع (الصاحب وموظفو الموقع) |
| IsActive | bit | لا | |
| MustChangePassword | bit | لا | عند أول دخول بكلمة مرور مؤقتة |
| FailedLoginCount | int | لا | |
| LockoutEndUtc | datetime2 | نعم | قفل مؤقت بعد 5 محاولات فاشلة |
| LastLoginAtUtc | datetime2 | نعم | |
| CreatedAtUtc / CreatedById | datetime2 / int | | |
| UpdatedAtUtc / UpdatedById | datetime2 / int | نعم | |

**ملاحظات:**
- **المستخدم لا يُحذف أبداً**: يُعطَّل بـ `IsActive = false` حفاظاً على الورديات والسجل المالي المرتبط به، فلا يوجد Soft Delete على هذا الجدول.
- العملاء ليسوا في هذا الجدول: العميل (بحساب أو بدونه) في `Customers` (المجموعة 4)، وحسابه على الموقع في `CustomerAccounts` (4.17).
- حسابات الموظفين تنشئها حساب الصاحب فقط، ولا يوجد تسجيل ذاتي للموظفين.

---

### 4.3 `Roles` — الأدوار (قوالب صلاحيات)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Name | nvarchar(100) | لا | |
| Scope | tinyint | لا | 1=Desktop, 2=Web |
| IsSystem | bit | لا | أدوار النظام لا تُحذف |
| Description | nvarchar(300) | نعم | |

**قيد:** فريد على `(Scope, Name)`.
**Seed:** `Owner` (Desktop) و`Owner` (Web) بكل الصلاحيات، و`Cashier` قالب جاهز يعدّله الصاحب.

---

### 4.4 `Permissions` — كتالوج الصلاحيات (Seed ثابت، لا يعدّله المستخدم)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Code | nvarchar(100) | لا | فريد، مثل `Products.Create` |
| Scope | tinyint | لا | 1=Desktop, 2=Web |
| Module | nvarchar(50) | لا | مثل Products, Sales, Reports |
| Page | nvarchar(50) | لا | الصفحة/الشاشة |
| Action | tinyint | لا | 1=View, 2=Create, 3=Update, 4=Delete, 5=Print, 6=Export, 7=Approve, 8=Special |
| NameAr | nvarchar(150) | لا | الاسم الظاهر في شاشة الصلاحيات |
| IsOwnerOnly | bit | لا | `1` = لا يُمنح لأحد غير الصاحب |

**صلاحيات خاصة (Action = Special) مهمة:**

| الكود | المعنى | Owner فقط؟ |
|---|---|---|
| `Sales.SellBelowMinPrice` | البيع بأقل من الحد الأدنى | نعم |
| `Invoices.EditApproved` | تعديل فاتورة معتمدة | لا (يمنحها الصاحب لمن يريد) |
| `Invoices.CancelApproved` | إلغاء فاتورة معتمدة | لا (يمنحها الصاحب لمن يريد) |
| `Stock.Adjust` | تعديل كمية المخزون | لا |
| `Discounts.Apply` | منح خصم على الفاتورة | لا |
| `Reports.ViewProfit` | رؤية الأرباح | لا |
| `Shifts.CloseAny` | إغلاق وردية غيره | نعم |
| `Terminals.Manage` | تسجيل وتعديل أجهزة الكاشير | نعم |
| `Terminals.View` | عرض أجهزة الكاشير | لا |
| `Shifts.View` | عرض الورديات | لا |
| `Printing.Use` | استخدام إعدادات الطباعة من الكاشير (`print-config`) | لا |
| `Shifts.Open` / `Shifts.Close` | فتح وإغلاق وردية | لا |
| `Users.Manage` | إدارة الموظفين والأدوار والصلاحيات | نعم |
| `ActivityLogs.View` | عرض سجل النشاط | نعم |
| `Settings.View` / `Settings.Update` | عرض وتعديل الإعدادات والفروع وقوالب الطباعة وطابعات الأجهزة | لا |

الكتالوج المنفَّذ: 140 صلاحية (104 Desktop و36 Web)، مصدرها الوحيد `PermissionCatalog`، وصلاحيات الصاحب فقط هي: `Users.Manage` و`ActivityLogs.View` و`Terminals.Manage` و`Shifts.CloseAny` و`Sales.SellBelowMinPrice`.

---

### 4.5 `RolePermissions` — صلاحيات كل دور

| العمود | النوع | ملاحظات |
|---|---|---|
| RoleId | int FK | PK مركّب |
| PermissionId | int FK | PK مركّب |

### 4.6 `UserRoles` — أدوار المستخدم

| العمود | النوع | ملاحظات |
|---|---|---|
| UserId | int FK | PK مركّب |
| RoleId | int FK | PK مركّب |

### 4.7 `UserPermissions` — تخصيص صلاحيات موظف بعينه

| العمود | النوع | ملاحظات |
|---|---|---|
| UserId | int FK | PK مركّب |
| PermissionId | int FK | PK مركّب |
| Effect | tinyint | 1=Allow, 2=Deny |

**الصلاحية الفعلية للمستخدم** = (صلاحيات أدواره) + (التخصيصات Allow) − (التخصيصات Deny).
ويُسمح فقط بصلاحيات من نفس نطاق المستخدم (`Desktop` لموظف المحل، `Web` لموظف الموقع).

---

### 4.8 `RefreshTokens` — الجلسات (للموظفين والعملاء)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| UserId | int FK | نعم | لحساب موظف |
| CustomerAccountId | int FK | نعم | لحساب عميل على الموقع |
| TokenHash | nvarchar(200) | لا | الـ Hash فقط، وفريد |
| ExpiresAtUtc | datetime2 | لا | |
| CreatedAtUtc | datetime2 | لا | |
| CreatedByIp | nvarchar(45) | نعم | |
| DeviceName | nvarchar(100) | نعم | اسم الجهاز/المتصفح |
| RevokedAtUtc | datetime2 | نعم | |
| ReplacedByTokenId | bigint | نعم | لتتبّع الـ Rotation وكشف إعادة الاستخدام |

**قيد:** `CHECK` يضمن أن واحداً فقط من `UserId` و`CustomerAccountId` غير فارغ.

---

### 4.9 `Terminals` — أجهزة الكاشير

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| BranchId | int FK | لا | |
| Name | nvarchar(100) | لا | مثل «كاشير 1» |
| MachineKey | nvarchar(100) | لا | فريد، يُولَّد عند أول تشغيل على الجهاز |
| IsActive | bit | لا | |
| CreatedAtUtc / CreatedById | datetime2 / int | | أعمدة التتبع الأربعة |
| UpdatedAtUtc / UpdatedById | datetime2 / int | نعم | |

---

### 4.10 `Shifts` — الورديات وجرد الدرج

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| BranchId | int FK | لا | |
| TerminalId | int FK | لا | |
| CashierId | int FK → Users | لا | |
| OpenedAtUtc | datetime2 | لا | |
| CreatedAtUtc / CreatedById | datetime2 / int | | أعمدة التتبع الأربعة، وكذلك `UpdatedAtUtc / UpdatedById` (نعم) |
| OpeningCash | decimal(18,2) | لا | الرصيد الافتتاحي في الدرج |
| ClosedAtUtc | datetime2 | نعم | |
| ClosedById | int FK → Users | نعم | |
| ExpectedCash | decimal(18,2) | نعم | يُحسب عند الإغلاق ويُحفظ كلقطة |
| ActualCash | decimal(18,2) | نعم | ما عدّه الكاشير فعلياً |
| Difference | decimal(18,2) | نعم | `ActualCash − ExpectedCash` (سالب = عجز) |
| Status | tinyint | لا | 1=Open, 2=Closed |
| Notes | nvarchar(500) | نعم | |
| RowVersion | rowversion | لا | |

**المعادلة:** `ExpectedCash = OpeningCash + المبيعات النقدية − المرتجعات النقدية − المصاريف النقدية ± السحب والإيداع` (من جداول المجموعات 4 و5، وكل صف فيها يحمل `ShiftId`).

**قيود:**
- Unique Filtered على `(CashierId) WHERE Status = 1`، أي وردية مفتوحة واحدة لكل كاشير.
- Unique Filtered على `(TerminalId) WHERE Status = 1`، أي وردية مفتوحة واحدة لكل جهاز.
- بعد الإغلاق (`Status = 2`) لا يُعدَّل الصف أبداً، وأي تصحيح يتم بقيد جديد في الخزنة مع تسجيله في السجل.

---

### 4.11 `ActivityLogs` — سجل النشاط (Append-only)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| CreatedAtUtc | datetime2 | لا | وقت العملية |
| UserId | int FK | نعم | `NULL` للعمليات التلقائية |
| BranchId | int FK | نعم | |
| TerminalId | int FK | نعم | |
| Action | nvarchar(100) | لا | مثل `Product.PriceChanged`, `Invoice.Cancelled`, `Stock.Adjusted` |
| EntityType | nvarchar(100) | لا | |
| EntityId | nvarchar(50) | نعم | |
| OldValues | nvarchar(max) | نعم | JSON |
| NewValues | nvarchar(max) | نعم | JSON |
| Reason | nvarchar(300) | نعم | سبب التعديل أو الإلغاء |
| IpAddress | nvarchar(45) | نعم | |

**فهارس:** `(EntityType, EntityId)`، و`(UserId, CreatedAtUtc)`، و`(CreatedAtUtc)`.
**الحماية:** لا `UPDATE` ولا `DELETE` من التطبيق (يرفضهما الـ Interceptor)، ويُمنعان على مستوى القاعدة في الإنتاج بـ `DENY UPDATE, DELETE` لحساب التشغيل (`docs/deploy/sql/01-app-login.sql`). `BranchId` و`TerminalId` مفاتيح أجنبية فعلية. الصاحب فقط يقرأ السجل، وتُسجَّل فيه كل محاولة إغلاق وردية.

**العمليات المطلوب تسجيلها (SHP-46):** إضافة منتج، تعديل سعر، خصم، إلغاء فاتورة، مرتجع، تعديل كمية، استلام فلوس من عميل، فتح وإغلاق وردية، وتعديل الصلاحيات.

---

### 4.12 `PrintProfiles` — قوالب الطباعة

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| BranchId | int FK | لا | |
| Kind | tinyint | لا | 1=BarcodeLabel, 2=Receipt |
| Name | nvarchar(100) | لا | مثل «ملصق صغير 32 مم» |
| WidthMm | decimal(6,2) | لا | عرض الملصق أو الورق |
| HeightMm | decimal(6,2) | نعم | |
| IsDefault | bit | لا | |
| IsActive | bit | لا | |
| CreatedAtUtc / CreatedById | datetime2 / int | | أعمدة التتبع الأربعة |
| UpdatedAtUtc / UpdatedById | datetime2 / int | نعم | | |

**قيود:** Unique Filtered على `(BranchId, Kind) WHERE IsDefault = 1`، وفريد على `(BranchId, Kind, Name)`. النوع والفرع لا يتغيّران بعد الإنشاء، وأول قالب من نوعه في الفرع يصبح الافتراضي.
**اسم الطابعة** لا يُحفظ هنا بل في `TerminalPrinters` (4.19) لكل جهاز، لأن أجهزة الكاشير تختلف في أسماء الطابعات (مثل Xprinter XP-370B).

### 4.13 `BarcodeLabelSettings` — تفاصيل الملصق (1:1 مع PrintProfiles)

مأخوذة من شاشة الإعدادات في البرنامج الحالي.

| العمود | النوع | ملاحظات |
|---|---|---|
| PrintProfileId | int PK/FK | |
| MarginTopMm / MarginLeftMm | decimal(6,2) | الهامش العلوي والأيسر |
| BarcodeHeightMm | decimal(6,2) | طول الباركود |
| Symbology | tinyint | 1=Code128, 2=QR |
| CodeSource | tinyint | أي كود يُطبع: 1=Barcode, 2=Code1, 3=Code2 |
| ShowItemName / ShowItemCode / ShowPrice / ShowStoreName | bit | |
| StoreNameText | nvarchar(100) | نص اسم المحل على الملصق |
| FontName | nvarchar(50) | |
| TitleFontSize / ItemNameFontSize / CodeFontSize / PriceFontSize | tinyint | |
| LabelsPerRow | tinyint | 1 أو 2 (ملصق مزدوج أفقي) |
| DoubleVertical | bit | ملصق مزدوج رأسي |
| GapBetweenLabelsMm | decimal(6,2) | المسافة بين الباركودين |
| PriceIncludesTax | bit | |
| ItemNameTwoLines | bit | اسم الصنف على سطرين |

### 4.14 `ReceiptSettings` — تفاصيل الإيصال (1:1 مع PrintProfiles)

| العمود | النوع | ملاحظات |
|---|---|---|
| PrintProfileId | int PK/FK | |
| ShowLogo | bit | |
| LogoImage | varbinary(max) | حد أقصى 200 KB |
| ShowStoreName / ShowBranchAddress / ShowPhone | bit | |
| ShowCashierName / ShowCustomerName | bit | |
| ShowWarrantyTerms | bit | يرتبط بـ SHP-50 |
| FooterNote | nvarchar(500) | ملاحظة للعميل |
| SectionsOrderJson | nvarchar(max) | ترتيب ظهور الأقسام |
| FontSize | tinyint | |
| Copies | tinyint | عدد النسخ |

---

### 4.15 `AppSettings` — إعدادات المحل

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| BranchId | int FK | نعم | `NULL` = إعداد عام لكل الفروع |
| Key | nvarchar(100) | لا | |
| Value | nvarchar(2000) | نعم | |

**قيد:** فريد على `(BranchId, Key)`.
**المفاتيح المسموحة فقط:** `StoreName`, `StorePhone`, `Currency` (الافتراضي `EGP`), `TaxEnabled` (الافتراضي `false`), `TaxRate` (الافتراضي `0`), `BusinessDayStartHour` (الافتراضي `0`، لأن المحل يقفل 12 منتصف الليل بتوقيت القاهرة). وقيمها تُطبَّع عند الحفظ: الاسم 1–100، الهاتف أرقام و`+` ومسافة وشرطة حتى 20، العملة 3 حروف كبيرة، الضريبة 0–100 بخانتين عشريتين، بداية اليوم 0–23.
**القراءة:** تجاوز الفرع ثم العام ثم الافتراضي. الجدول بلا Query Filter، والخدمة هي التي تقيّد موظف الفرع بفرعه. `null` يزيل تجاوز الفرع، ولا يُحذف الإعداد العام.

---

### 4.16 `DocumentSequences` — ترقيم المستندات

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| BranchId | int FK | لا | |
| DocType | tinyint | لا | 1=SaleInvoice, 2=PurchaseInvoice, 3=SaleReturn, 4=PurchaseReturn, 5=ShippingOrder, 6=WebOrder, 7=Exchange |
| Year | smallint | لا | `0` = بدون إعادة ترقيم سنوي |
| Prefix | nvarchar(10) | نعم | |
| LastNumber | bigint | لا | آخر رقم مستخدم |
| RowVersion | rowversion | لا | |

**قيد:** فريد على `(BranchId, DocType, Year)`.
**الصيغة:** `{Prefix}{Year}-{Number:000000}`، وعند `Year = 0` يُحذف جزء السنة فيطلع `S-000001`. التنفيذ الحالي يستخدم `Year = 0` فقط (ترقيم متصل بلا إعادة سنوية)، والـ Seeder وإضافة فرع جديد ينشئان صفاً لكل نوع مستند، وغياب الصف يرمي استثناء ولا يُنشأ عند الطلب.
**البادئات:** `S` فاتورة بيع، `P` شراء، `SR` مرتجع بيع، `PR` مرتجع شراء، `SH` شحن، `W` طلب موقع، `EX` استبدال.
**الزيادة** تتم داخل المعاملة نفسها التي تحفظ المستند (`UPDATE ... OUTPUT inserted.LastNumber`) لضمان عدم تكرار الرقم مع وجود أكثر من كاشير، وتخدمها `IDocumentNumberService` التي ترفض العمل خارج معاملة (مُثبت باختبار 50 معاملة متوازية). في المجموعة 4: تُؤخذ الأرقام آخر المعاملة لتقليل خطر الـ deadlock.

### 4.17 `CustomerAccounts` — حسابات عملاء الموقع

جدول منفصل عن `Users`: لا يحمل أدواراً ولا صلاحيات إدارية، وكل صف مرتبط بعميل واحد.

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| CustomerId | int | لا | فريد (1:1). لا Foreign Key حتى المجموعة 4 التي تنشئ `Customers` |
| Email | nvarchar(256) | لا | فريد |
| PasswordHash | nvarchar(500) | نعم | `NULL` لمن دخل بجوجل فقط |
| GoogleSubject | nvarchar(100) | نعم | فريد (Filtered) |
| IsActive | bit | لا | |
| FailedLoginCount | int | لا | |
| LockoutEndUtc | datetime2 | نعم | |
| LastLoginAtUtc | datetime2 | نعم | |
| CreatedAtUtc | datetime2 | لا | |
| IsDeleted / DeletedAtUtc | bit / datetime2 | | Soft Delete |

**ملاحظات:**
- الاسم والهاتف والعناوين المحفوظة في `Customers` وما يرتبط بها (المجموعتان 4 و9).
- الشراء بدون حساب ينشئ صفاً في `Customers` فقط. والقسايم والمفضلة تتطلب `CustomerAccounts`.
- عند التسجيل لاحقاً بنفس رقم الهاتف نربط الحساب بالعميل الموجود بدل إنشاء عميل مكرر (القاعدة التفصيلية في المجموعة 4).

### 4.18 `CustomerPasswordResets` — استعادة كلمة المرور (WEB-10)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| CustomerAccountId | int FK | لا | |
| TokenHash | nvarchar(200) | لا | الـ Hash فقط |
| ExpiresAtUtc | datetime2 | لا | |
| UsedAtUtc | datetime2 | نعم | الرمز يُستخدم مرة واحدة |
| CreatedAtUtc | datetime2 | لا | |

### 4.19 `TerminalPrinters` — طابعات كل جهاز كاشير

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| TerminalId | int FK | لا | |
| Kind | tinyint | لا | 1=BarcodeLabel, 2=Receipt |
| PrinterName | nvarchar(200) | لا | اسم الطابعة كما يراه Windows على هذا الجهاز |
| PrintProfileId | int FK | نعم | القالب المستخدم، و`NULL` = القالب الافتراضي للفرع |

**قيد:** فريد على `(TerminalId, Kind)`.

### 4.20 `IdempotencyKeys` — منع تكرار العمليات المالية

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| UserId | int FK | لا | |
| Key | nvarchar(100) | لا | يرسله العميل في ترويسة `Idempotency-Key` |
| Method | nvarchar(10) | لا | |
| Path | nvarchar(300) | لا | |
| RequestHash | nvarchar(64) | لا | بصمة جسم الطلب |
| StatusCode | int | نعم | رد العملية الأولى |
| ResponseBody | nvarchar(max) | نعم | |
| CreatedAtUtc | datetime2 | لا | |
| ExpiresAtUtc | datetime2 | لا | تُحذف الصفوف المنتهية دورياً |

**قيد:** فريد على `(UserId, Key)`.
**السلوك:** نفس المفتاح مع نفس الطلب يرجع الرد الأول بدون تنفيذ ثانٍ، ومع طلب مختلف يرجع 422.

---

## 5. قواعد العمل الخاصة بالمجموعة

1. يوجد دائماً مستخدم Owner واحد على الأقل، ولا يمكن حذفه أو تعطيله من غيره.
2. حسابات الموظفين تنشئها حساب الصاحب فقط، وتسجيل الموقع لا ينشئ إلا صفاً في `CustomerAccounts` ولا يمنح أي صلاحية إدارية.
3. صلاحيات موظف المحل من نطاق Desktop فقط، وموظف الموقع من نطاق Web فقط.
4. الصلاحيات المعلّمة `IsOwnerOnly` (مثل البيع بأقل من الحد الأدنى) لا تُمنح لغير الصاحب مهما كان الدور.
5. التحقق من الصلاحية يتم في الـ API (Policy لكل Permission) ولا يُكتفى بإخفاء الأزرار.
6. Access Token مدته 30 دقيقة مع Refresh Token بـ Rotation وكشف إعادة الاستخدام، وتُلغى الجلسات عند تعطيل الحساب أو تغيير كلمة المرور.
7. بعد 5 محاولات دخول فاشلة يُقفل الحساب مؤقتاً.
8. لا يُسجَّل بيع من البرنامج إلا داخل وردية مفتوحة للكاشير على جهازه (قرار معتمد). أما طلبات الموقع فلا ترتبط بوردية.
9. إغلاق الوردية يتطلب إدخال الرصيد الفعلي، فيُحسب العجز أو الزيادة ويُحفظ.
10. الوردية المغلقة لا تُعدَّل، وأي تصحيح يتم بقيد جديد ويُسجَّل في `ActivityLogs`.
11. `ActivityLogs` للإضافة فقط، وأي عملية مالية ملغاة أو معدّلة تبقى محفوظة بقيمها القديمة والجديدة.
12. تعديل أو حذف عملية مالية معتمدة يتطلب `Invoices.EditApproved` أو `Invoices.CancelApproved` مع كتابة سبب.
13. إعدادات الطباعة تُحفظ لكل فرع، ويمكن حفظ أكثر من مقاس لكل نوع، مع مقاس افتراضي واحد.
14. الدرج لكل جهاز: وردية واحدة مفتوحة لكل جهاز، وللكاشير وردية واحدة مفتوحة في الوقت نفسه.
15. اسم الطابعة والقالب المستخدم يُحفظان لكل جهاز في `TerminalPrinters`.
16. أدوار الصاحب مخفية ومقفولة (لا تظهر في القوائم ولا تُعدَّل أو تُحذف من الـ API).
17. اسم دور النظام (`Cashier`) مقفول ولا يُحذف، ولا يُحذف دور معيَّن لموظفين.
18. الـ Seeder يمنح قالب `Cashier` الصلاحيات **الجديدة فقط**، فلا يمسح تعديلات الصاحب على الدور.
19. الكيانات التشغيلية (`Terminal`, `Shift`, `PrintProfile`) و`ActivityLog` تطبّق `IBranchOwned`، وفلتر عام يعزل الفروع، و`BranchId` يُملأ تلقائياً عند الإنشاء. موظف الفرع لا يرى ولا يعدّل موارد فرع آخر (النتيجة `404`)، والصاحب يرى كل الفروع.
20. العمليات المالية (المجموعات 3 و4 وما بعدها) تدعم `Idempotency-Key` لمنع تكرارها عند إعادة المحاولة.
21. لا يُعطَّل فرع به موظفون فعّالون أو وردية مفتوحة، ولا جهاز عليه وردية مفتوحة، ولا موظف بوردية مفتوحة (ولا يُنقل لفرع آخر).
22. ملاحظة الإغلاق إلزامية عند وجود فرق بين المتوقع والفعلي، وكل محاولة إغلاق تُسجَّل ويراجعها الصاحب. الكاشير يرى المتوقع والفرق بعد الإغلاق فقط، ويرى ورديته فقط.
23. قالب الطباعة لا يُحذف وهو الافتراضي أو مستخدَم في طابعة جهاز، والحذف حقيقي و`IsActive` يتغيّر بالتعديل.
24. اسم المستخدم ونوعه لا يتغيّران بعد الإنشاء، ونطاق الدور ثابت، والدور يحتاج صلاحية واحدة على الأقل.

---

## 6. القرارات المعتمدة

| # | القرار | المعتمد |
|---|---|---|
| 1 | طريقة الصلاحيات | **دور + تخصيص لكل موظف** (`UserPermissions`) |
| 2 | حسابات عملاء الموقع | **جدول منفصل** (`CustomerAccounts`) بدل `Users` |
| 3 | اسم الطابعة | **يُحفظ في القاعدة لكل جهاز** (`TerminalPrinters`) |
| 4 | البيع بدون وردية | **ممنوع** (لازم وردية مفتوحة) |
| 5 | الدرج | **درج لكل جهاز (Terminal)**، ووردية واحدة مفتوحة لكل جهاز |

---

## 7. ما تعتمد عليه المجموعات القادمة من هذه المجموعة

| الجدول | يستخدمه |
|---|---|
| `Branches.Id` | كل الجداول التشغيلية |
| `Users.Id` | `CreatedById`، الكاشير، البائع، المستلم، الموظف |
| `Shifts.Id` | فواتير البيع، المدفوعات، المرتجعات، المصاريف النقدية، حركة الخزنة |
| `Terminals.Id` | الورديات، السجل |
| `DocumentSequences` | أرقام الفواتير والمرتجعات والطلبات |
| `ActivityLogs` | كل عملية حساسة في أي مجموعة |
| `PrintProfiles` / `TerminalPrinters` | الطباعة من المبيعات والمنتجات |
| `CustomerAccounts.Id` | سلة الموقع، المفضلة، القسايم، التقييمات (المجموعة 9) |

---

> ملاحظة للمجموعات القادمة: فاتورة البيع من البرنامج يكون `ShiftId` فيها **إلزامياً**، وطلب الموقع لا يحمل `ShiftId`.

---

## 8. تعديلات التنفيذ على الإصدار 4 (الإصدار 5)

| # | التعديل | سببه |
|---|---|---|
| 1 | أعمدة التتبع الأربعة على كل جدول Auditable | قرار قبل 2.1 |
| 2 | `CustomerAccounts.CustomerId` إجباري وفريد بدون Foreign Key | `Customers` تأتي في المجموعة 4 |
| 3 | `Invoices.EditApproved` و`Invoices.CancelApproved` تُمنحان | قرار قبل 2.6: الصاحب يقرر |
| 4 | كتالوج الصلاحيات: 140 صلاحية، وصاحب فقط: 5 | 2.6 |
| 5 | `ActivityLogs.BranchId` و`TerminalId` مفاتيح أجنبية، وفلتر الفرع على السجل | 5.1 |
| 6 | فريد على `PrintProfiles (BranchId, Kind, Name)` | 6.1 (Migration `AddPrintProfileNameIndex`) |
| 7 | مفاتيح `AppSettings` المسموحة وتطبيع القيم وتجاوز الفرع | 6.3 |
| 8 | ترقيم متصل (`Year = 0`) وخدمة ترقيم بمعاملة إلزامية | 5.4 و6.4 |
| 9 | `DENY UPDATE, DELETE` على `ActivityLogs` في الإنتاج | 7.3 |
| 10 | القواعد 21 إلى 24 | 5.2 إلى 5.5 و6.1 |

---

## 9. الخطوة التالية

ننتقل إلى **المجموعة 2: المنتجات والمخزون** بعد مراجعة ERD لها.
