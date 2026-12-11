# ERD — المجموعة 2: المنتجات والمخزون

> المشروع: Elmahata Store (محل إكسسوارات الموبايلات)
> المرجع: وثيقة المتطلبات v4 + `docs/erd/ERD-01-Foundation.md` (الإصدار 5) + `docs/PROJECT-STATE.md`
> المسار في المستودع: `docs/erd/ERD-02-Products-Inventory.md`
> الإصدار: **5** (بعد قرارات صاحب المشروع الـ 11 وتأكيد التفاصيل الخمس، ومُطابَق لكود المجموعة 1: 655 اختباراً و20 جدولاً، ثم لتنفيذ المجموعة 2 كما هو في القسم 11)
> الحالة: **معتمدة للتنفيذ**، وأي تعديل بعد ذلك يُسجَّل في القسم 7.

---

## 0. حزمة السياق للجلسة الجديدة

كل مجموعة في جلسة مستقلة، والجلسة لا ترى الكود. أرسل الملفات بمساراتها الكاملة، ولا تبدأ الجلسة بدونها.

### أ) جلسة مراجعة هذا الـ ERD (تصميم فقط)

| الملف | السبب |
|---|---|
| هذا الملف | موضوع المراجعة |
| `docs/erd/ERD-01-Foundation.md` و`docs/PROJECT-STATE.md` | الاتفاقيات وما نُفِّذ |
| `docs/v4.pdf` | المرجع الأعلى للمتطلبات |
| `backend/src/Elmahata.Application/Authorization/PermissionCatalog.cs` | مطابقة الصلاحيات المطلوبة مع الـ 140 الموجودة (القسم 6) |

### ب) جلسة التنفيذ (كود الـ Backend)

| الطبقة | الملفات | السبب |
|---|---|---|
| Domain | `Common/AuditableEntity.cs`، `ISoftDelete.cs`، `IBranchOwned.cs`، `Money.cs` | أساس الكيانات |
| Domain | `Numbering/DocumentType.cs`، `Numbering/DocumentSequence.cs`، `Printing/PrintingEnums.cs` (نموذج للـ Enums) | سنضيف أنواعاً |
| Domain | `Shifts/Shift.cs` (نموذج كيان بقواعد) و`Activity/ActivityLog.cs` (نموذج Append-only) | الأسلوب |
| Application | `Common/Result.cs`، `ResultOfT.cs`، `Error.cs`، `ErrorCodes.cs`، `ErrorType.cs`، `PagedResult.cs`، `ValidationMessages.cs`، `CashAmountAttribute.cs` | الأخطاء والتحقق |
| Application | `Abstractions/IAppDbContext.cs`، `IClock.cs`، `ICurrentUser.cs`، `IActivityLogger.cs`، `ISaveConflictDetector.cs`، `IUserLock.cs` | الواجهات |
| Application | `Activity/ActivityActions.cs`، `ActivityEntityTypes.cs`، `ActivityValues.cs` | تسجيل النشاط |
| Application | `Idempotency/IdempotencyService.cs` | قواعد `[Idempotent]` ومعاملاته |
| Application | `Numbering/IDocumentNumberService.cs`، `DefaultDocumentSequences.cs`، `DocumentNumberFormat.cs` | ترقيم الكود الداخلي والجرد |
| Application | وحدة كاملة كنموذج: `Terminals/` (الأخطاء، الطلبات، التفاصيل، Reader، Service، Snapshot) و`Shifts/ShiftService.cs` | أسلوب الخدمات والمعاملات |
| Infrastructure | `Persistence/AppDbContext.cs`، `UserRowLock.cs`، `SaveConflictDetector.cs`، `ConnectionStringPolicy.cs` | الفلاتر وقفل الصفوف |
| Infrastructure | `Persistence/Interceptors/*.cs` (الأربعة) | سنعدّل منها |
| Infrastructure | `Persistence/Configurations/OperationsConfigurations.cs` و`PrintingConfigurations.cs` | أسلوب الـ Fluent API |
| Infrastructure | `Persistence/Seeding/DatabaseSeeder.cs`، `Numbering/DocumentNumberService.cs`، `DependencyInjection.cs` | الـ Seed والترقيم والتسجيل |
| API | `Controllers/ApiControllerBase.cs`، `ShiftsController.cs`، `Common/ErrorResponses.cs`، `Idempotency/IdempotencyFilter.cs`، `Shifts/ShiftRegistration.cs`، `Program.cs` | أسلوب الـ Controllers والتسجيل |
| Tests | `IntegrationTests/Support/DatabaseTest.cs`، `ApiFactory.cs`، `ShiftTestBase.cs`، `ShiftTests.cs`، `DocumentNumberServiceTests.cs` | أساس الاختبارات والتزامن |
| Tests | `ArchitectureTests/CodingRuleTests.cs`، `NamespaceTests.cs`، `ControllerConventionTests.cs` | قواعد يجب احترامها |
| Deploy | `docs/deploy/sql/01-app-login.sql` | سنضيف `DENY` على `StockMovements` |

> أرسل ملف `.csproj` للمشروع المعني عند إضافة باكدج (`ClosedXML` في المرحلة G).

---

## 1. نطاق المجموعة

| الداخل في المجموعة | الأكواد في الوثيقة |
|---|---|
| المنتجات والفئات والماركات، والبحث والتصفية | SHP-01، SHP-02 |
| طباعة الباركود (بيانات الملصق من الباك إند) | SHP-03 |
| الأكواد المتعددة للمنتج | SHP-32 |
| خصائص المنتج المرنة (لون، مقاس، موديل، وما يضيفه الصاحب) | SHP-34 |
| تنبيه نقص الكمية | SHP-35 |
| حركة المنتج (دفتر الحركة) | SHP-36 |
| تقارير المنتجات (الناقصة والراكدة) | SHP-37 (الأكثر والأقل مبيعاً بعد المجموعة 4) |
| الجرد وتسوية الفروق (مع تجميد البيع) | SHP-38 |
| الأرقام التسلسلية IMEI (جديد ومستعمل) | SHP-39 |
| تكلفة المنتج بالمتوسط المرجح (لكل فرع وللشركة، وكلاهما مخزَّن) | SHP-43 |
| تصفية الحركة والأرصدة **بالقسم** (مع أقسامه الفرعية) وملخص الحركة بالفترة | SHP-22 (الجانب المخزني)، SHP-36، SHP-37 |
| المخزون غير القابل للبيع في جدول منفصل عن البضاعة | SHP-06، SHP-08 |
| سياسات الاسترجاع والاستبدال والضمان لكل منتج (تُخزَّن هنا) | SHP-49، SHP-50 |
| استيراد المنتجات والأرصدة الافتتاحية من Excel (من البرنامج القديم) | قرار العميل |

**خارج المجموعة:**
- فواتير الشراء وإدخال الكميات (المجموعة 3): تستدعي `IStockService` هنا.
- فواتير البيع وخصم الكميات (المجموعة 4).
- صور المنتجات وعرضها على الموقع وأسعار الموقع المخصصة والبحث التقريبي (المجموعة 9).
- الخصومات والعروض (المجموعة 6).
- أرصدة الموردين والعملاء الافتتاحية (تُستورد مع مجموعتيهما).
- وحدات القياس (ظهرت في البرنامج القديم ولم تُطلب).

---

## 2. اتفاقيات مطبّقة من المجموعة 1 (كما هي في الكود)

| البند | القاعدة |
|---|---|
| المفاتيح | `int IDENTITY` للجداول الصغيرة، و`bigint IDENTITY` لما يكبر (الحركات، القطع، بنود الجرد، دفعات الاستيراد) |
| الفلوس | `decimal(18,2)` للأسعار والمبالغ، و`decimal(18,4)` لتكلفة الوحدة. وكل تقريب عبر `Money` فقط (يفرضه اختبار معماري) |
| الوقت | عبر `IClock` فقط، والتخزين UTC. ولا `DateTime.UtcNow` خارج `SystemClock` |
| الحذف | Soft Delete (`ISoftDelete`) للفئات والماركات والمنتجات والمتغيرات، مع Query Filter. الخصائص وقيمها تُعطَّل ولا تُحذف |
| التتبع | `AuditableEntity` (الأعمدة الأربعة) تُملأ من `AuditInterceptor` |
| الفرع | `IBranchOwned` على `StockLevel` و`StorageLevel` و`VariantBranchCost` و`StockMovement` و`ProductUnit` و`StockCount` و`ImportBatch`. فلتر عام يعزل الفروع، و`BranchId` يُملأ تلقائياً، والصاحب (بلا فرع) يمرّره صراحة. الكتالوج (المنتجات والمتغيرات والخصائص والأكواد والفئات والماركات) **عام** لكل الفروع |
| الإضافة فقط | `StockMovements` تُضاف إلى الحارس نفسه الذي يحمي `ActivityLogs` (علامة `IAppendOnly`، الخطوة 0.2) |
| السجل | كل عملية حساسة تكتب `ActivityLogs` **في نفس `SaveChanges`** عبر `IActivityLogger` |
| الأخطاء | `Result` و`Error` بأكواد `snake_case` في `ErrorCodes`، ورسائل التحقق **بالعربية** في `ValidationMessages` (يفرضها اختبار معماري) |
| الصلاحيات | `[HasPermission("Module.Action")]` وكتالوج `PermissionCatalog` المصدر الوحيد |
| المسارات | `api/v1/[controller]` بـ kebab-case تلقائياً (مثل `stock-counts`) |
| التكرار | العمليات المالية والمخزنية بالـ POST تستخدم `[Idempotent]`، ويُرسل `Idempotency-Key` |
| ممنوع | `ExecuteUpdate` و`ExecuteDelete` على أي جدول (يتجاوزان الـ Interceptors والفلاتر) |
| الاختبارات | وحدات + تكامل على `Elmahata_Test` بـ Respawn، وكل Endpoint بصلاحية معلنة (اختبار آلي) |

---

## 3. المخطط (ERD)

```mermaid
erDiagram
    Categories ||--o{ Categories : "ParentId"
    Categories ||--o{ Products : ""
    Brands ||--o{ Products : ""
    Products ||--|{ ProductVariants : "كل منتج له SKU واحد على الأقل"
    Products ||--o{ ProductOptions : "الخصائص التي يستخدمها"
    VariantAttributes ||--o{ ProductOptions : ""
    VariantAttributes ||--o{ VariantAttributeValues : ""
    ProductVariants ||--o{ ProductVariantValues : ""
    VariantAttributeValues ||--o{ ProductVariantValues : ""
    ProductVariants ||--|{ ProductCodes : "أكواد متعددة"
    ProductVariants ||--o{ StockLevels : "البضاعة"
    ProductVariants ||--o{ StorageLevels : "المخزون"
    ProductVariants ||--o{ VariantBranchCosts : "متوسط تكلفة الفرع"
    ProductVariants ||--o| VariantCosts : "تكلفة الشركة"
    Branches ||--o{ StockLevels : ""
    Branches ||--o{ StorageLevels : ""
    Branches ||--o{ VariantBranchCosts : ""
    ProductVariants ||--o{ StockMovements : ""
    Branches ||--o{ StockMovements : ""
    Shifts ||--o{ StockMovements : "اختياري"
    ProductVariants ||--o{ ProductUnits : "IMEI / Serial"
    Branches ||--o{ ProductUnits : ""
    ProductUnits ||--o{ StockMovements : "اختياري"
    Branches ||--o{ StockCounts : ""
    StockCounts ||--o{ StockCountLines : ""
    ProductVariants ||--o{ StockCountLines : ""
    StockCountLines ||--o{ StockCountUnits : ""
    ProductUnits ||--o{ StockCountUnits : ""
    Branches ||--o{ ImportBatches : ""
    ImportBatches ||--o{ StockMovements : "الرصيد الافتتاحي"
```

**الفكرة المركزية:** كل ما يُباع أو يُخزَّن أو يُطبع له باركود هو **متغير (ProductVariant)** وليس المنتج. المنتج بدون خصائص له متغير افتراضي واحد، فتتعامل كل الجداول اللاحقة (الفواتير، الحركة، الأرقام التسلسلية) مع `VariantId` بنفس الطريقة.

**البضاعة والمخزون:** جدولان منفصلان، فلا يظهر المخزون في أي استعلام بيع بالخطأ. `StockLevels` للبضاعة القابلة للبيع، و`StorageLevels` للمخزون غير القابل للبيع.

**19 جدولاً** في هذه المجموعة.

---

## 4. الجداول

> كل جدول Auditable يحمل `CreatedAtUtc/ById` و`UpdatedAtUtc/ById`، وكل جدول Soft Delete يحمل `IsDeleted/DeletedAtUtc`.

### 4.1 `Categories` — الفئات (شجرية، وتُستخدم كأقسام للموقع)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| ParentId | int FK | نعم | `NULL` = فئة رئيسية. العمق حتى 3 مستويات |
| Name | nvarchar(100) | لا | فريد داخل نفس الأب |
| DisplayOrder | int | لا | |
| Path | nvarchar(200) | لا | مسار الشجرة مثل `/1/5/12/` يُحدَّث من التطبيق لتصفية القسم مع كل أقسامه الفرعية بسرعة |
| IsActive | bit | لا | |
| Auditable + SoftDelete | | | |

**قيد:** فهرس على `Path`، وفريد على `(ParentId, Name)`، ولا يُحذف قسم له منتجات أو فروع نشطة، ولا تُنشأ دورة (فئة تحت نفسها).

### 4.2 `Brands` — الماركات

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Name | nvarchar(100) | لا | فريد |
| IsActive | bit | لا | |
| Auditable + SoftDelete | | | |

### 4.3 `Products` — المنتجات (الكتالوج)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Name | nvarchar(200) | لا | |
| SearchText | nvarchar(500) | لا | نص مُطبَّع للبحث (أ/إ/آ→ا، ة→ه، ى→ي، حذف التشكيل، lower-case) يُحدَّث من التطبيق |
| CategoryId | int FK | نعم | |
| BrandId | int FK | نعم | |
| Description | nvarchar(1000) | نعم | |
| IsSerialTracked | bit | لا | `1` = يُتابَع بـ IMEI أو Serial لكل قطعة |
| ReturnAllowed | bit | لا | الافتراضي `1` |
| ReturnDays | int | نعم | مدة الاسترجاع بالأيام (`NULL` = غير محدد) |
| ExchangeDays | int | نعم | مدة الاستبدال |
| WarrantyDays | int | نعم | مدة الضمان |
| PolicyNotes | nvarchar(500) | نعم | شروط الاسترجاع حسب نوع المنتج |
| IsActive | bit | لا | |
| Auditable + SoftDelete | | | |

**قيود:** فهرس على `SearchText` و`CategoryId` و`BrandId`، ولا يُغيَّر `IsSerialTracked` بعد وجود أي حركة على أي متغير.

### 4.4 `VariantAttributes` — خصائص المتغيرات (يضيفها الصاحب)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Name | nvarchar(50) | لا | فريد (مثل: اللون، المقاس، الموديل، السعة) |
| DisplayOrder | int | لا | |
| IsActive | bit | لا | تُعطَّل ولا تُحذف |
| Auditable | | | |

### 4.5 `VariantAttributeValues` — قيم الخصائص

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| AttributeId | int FK | لا | |
| Value | nvarchar(100) | لا | فريد داخل نفس الخاصية (مثل: أسود، iPhone 15، 128GB) |
| SearchText | nvarchar(200) | لا | مُطبَّع للبحث |
| DisplayOrder | int | لا | |
| IsActive | bit | لا | تُعطَّل ولا تُحذف |
| Auditable | | | |

**قيد:** فريد على `(AttributeId, Value)`.

### 4.6 `ProductOptions` — خصائص كل منتج

| العمود | النوع | ملاحظات |
|---|---|---|
| ProductId | int FK | PK مركّب |
| AttributeId | int FK | PK مركّب |
| DisplayOrder | int | |

الخصائص التي يتفرّع بها المنتج (مثل: غلاف → الموديل واللون). **حد أقصى 6 خصائص لكل منتج.**

### 4.7 `ProductVariants` — المتغيرات (SKU)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| ProductId | int FK | لا | |
| AttributesKey | nvarchar(150) | لا | بصمة القيم مرتبة (`attrId=valueId;...`)، وفارغة للمتغير الافتراضي بلا خصائص |
| DisplayName | nvarchar(300) | لا | اسم المنتج + القيم، يُحدَّث من التطبيق |
| SearchText | nvarchar(600) | لا | اسم المنتج + القيم مُطبَّعة للبحث |
| IsDefault | bit | لا | المتغير الافتراضي للمنتج |
| SalePrice | decimal(18,2) | لا | سعر البيع في المحل |
| MinSalePrice | decimal(18,2) | لا | أقل سعر مسموح للموظف |
| WebPrice | decimal(18,2) | نعم | سعر الموقع (`NULL` = نفس سعر المحل) |
| LastPurchaseCost | decimal(18,4) | نعم | آخر سعر شراء |
| ReorderLevel | int | لا | حد التنبيه لنقص الكمية (0 = بدون تنبيه) |
| IsActive | bit | لا | |
| Auditable + SoftDelete | | | |

**قيود:**
- `CHECK (MinSalePrice <= SalePrice)` و`CHECK (SalePrice >= 0)`.
- متغير افتراضي واحد لكل منتج (Filtered Unique على `ProductId WHERE IsDefault = 1`).
- فريد على `(ProductId, AttributesKey)` لمنع تكرار نفس التركيبة.
- لا يظهر أي متوسط تكلفة هنا. التكلفة في `VariantBranchCosts` و`VariantCosts` (4.12) ولا تُعرض إلا لمن يملك `Products.ViewCost`.

### 4.8 `ProductVariantValues` — قيم كل متغير

| العمود | النوع | ملاحظات |
|---|---|---|
| VariantId | int FK | PK مركّب |
| AttributeId | int FK | PK مركّب (قيمة واحدة لكل خاصية في المتغير) |
| ValueId | int FK | |

**قاعدة:** كل خاصية في `ProductOptions` للمنتج يجب أن تأخذ قيمة في كل متغير من متغيراته.

### 4.9 `ProductCodes` — الأكواد المتعددة

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| VariantId | int FK | لا | |
| Code | nvarchar(100) | لا | يُقصّ منه الفراغات قبل الحفظ |
| CodeType | tinyint | لا | 1=Barcode, 2=Code1, 3=Code2, 4=Other (نفس قيم `BarcodeCodeSource` + Other) |
| IsPrimary | bit | لا | الكود الأساسي الذي يُطبع افتراضياً |
| IsActive | bit | لا | |
| CreatedAtUtc / CreatedById | | | |

**قيود:**
- **`Code` فريد على مستوى كل الجدول** (بما فيه غير النشط)، فالسكانر يصل دائماً لمتغير واحد، ولا يُعاد استخدام كود قديم لمنتج آخر.
- كود أساسي نشط واحد لكل متغير (Filtered Unique).
- الكود يُعطَّل ولا يُحذف.
- لو لم يُدخل المستخدم كوداً يُولَّد كود داخلي `EK` + 8 أرقام (`EK00000001`)، من رقم `IDocumentNumberService` (نوع جديد `ProductCode`) وتنسيقه في خدمة الأكواد نفسها، لأن صيغة `DocumentNumberFormat` الحالية (`S-000001`) فيها شرطة.

**سيناريو العميل:** المنتج موجود وجاءت فاتورة من مورد آخر بباركود مختلف: يختار المحل المنتج الموجود ويضيف الكمية، ويُضاف الباركود الجديد كـ `ProductCodes` بنفس المتغير.

### 4.10 `StockLevels` — أرصدة **البضاعة** (القابلة للبيع) — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| VariantId | int FK | لا | PK مركّب |
| BranchId | int FK | لا | PK مركّب |
| Quantity | int | لا | الكمية الموجودة. **قد تكون سالبة** فقط عند بيع الصاحب بما يتجاوز الرصيد (القاعدة 9) |
| ReservedQuantity | int | لا | المحجوز لطلبات الموقع المعلقة |
| UpdatedAtUtc | datetime2 | لا | من `IClock` |
| RowVersion | rowversion | لا | |

**قيود CHECK:** `ReservedQuantity >= 0`، و`(ReservedQuantity = 0 OR ReservedQuantity <= Quantity)`.

**المتاح للبيع = `Quantity − ReservedQuantity`** (و0 إذا كانت الكمية سالبة). الصف يُنشأ عند أول حركة.

### 4.11 `StorageLevels` — أرصدة **المخزون** (غير القابل للبيع) — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| VariantId | int FK | لا | PK مركّب |
| BranchId | int FK | لا | PK مركّب |
| Quantity | int | لا | `CHECK (Quantity >= 0)` دائماً (لا بالسالب هنا) |
| UpdatedAtUtc | datetime2 | لا | |
| RowVersion | rowversion | لا | |

لا حجز ولا بيع من هذا الجدول، وأي استعلام بيع لا يلمسه. النقل بينه وبين البضاعة عبر `IStockService` (القاعدة 11).

### 4.12 `VariantBranchCosts` — متوسط التكلفة لكل متغير وفرع — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| VariantId | int FK | لا | PK مركّب |
| BranchId | int FK | لا | PK مركّب |
| AverageCost | decimal(18,4) | لا | المتوسط المرجح للفرع (على كمية الفرع في البضاعة والمخزون معاً) |
| UpdatedAtUtc | datetime2 | لا | |
| RowVersion | rowversion | لا | |

وتكلفة بيع أي فرع تأخذ **متوسط ذلك الفرع**. أما تكلفة الشركة فمخزَّنة في الجدول التالي.

### 4.12 ب `VariantCosts` — تكلفة الشركة (متوسط مرجح على كل الفروع)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| VariantId | int FK | لا | PK |
| AverageCost | decimal(18,4) | لا | المتوسط المرجح للشركة |
| UpdatedAtUtc | datetime2 | لا | من `IClock` |
| RowVersion | rowversion | لا | |

بلا `BranchId` (تخص الشركة)، ولا تظهر إلا لمن يملك `Products.ViewCost`. **تُحدَّث في نهاية كل معاملة تغيّر كمية أو تكلفة فرع**، وتحت قفل صفها (القاعدة 18)، ولا تُحدَّث من أي مكان آخر.

### 4.13 `StockMovements` — دفتر حركة المخزون (Append-only) — `IBranchOwned`، `IAppendOnly`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| VariantId | int FK | لا | |
| BranchId | int FK | لا | |
| Location | tinyint | لا | 1=Goods (البضاعة)، 2=Storage (المخزون) |
| Type | tinyint | لا | انظر الجدول بالأسفل |
| QuantityChange | int | لا | موجب (دخول) أو سالب (خروج)، ولا يساوي صفراً |
| QuantityAfter | int | لا | الرصيد بعد الحركة (يسهّل عرض الدفتر) |
| UnitCost | decimal(18,4) | لا | تكلفة الوحدة وقت الحركة |
| CostUnknown | bit | لا | `1` لو لم تتوفر تكلفة وقت البيع بالسالب (القاعدة 9) |
| IsNegativeOverride | bit | لا | `1` لو كانت الحركة بيعاً بما يتجاوز الرصيد بصلاحية الصاحب |
| SourceType | tinyint | نعم | نوع المستند (`DocumentType`) |
| SourceId | bigint | نعم | رقم المستند |
| SourceLineId | bigint | نعم | رقم سطر المستند |
| ProductUnitId | bigint FK | نعم | للقطع ذات IMEI/Serial |
| TransferGroupId | uniqueidentifier | نعم | يربط طرفي النقل بين البضاعة والمخزون |
| ShiftId | bigint FK | نعم | الوردية (لحركات البيع) |
| ImportBatchId | bigint FK | نعم | دفعة الاستيراد (للرصيد الافتتاحي) |
| Reason | nvarchar(300) | نعم | **إلزامي** للتعديل اليدوي وتسوية الجرد والبيع بالسالب |
| CreatedAtUtc | datetime2 | لا | من `IClock` |
| CreatedById | int FK | نعم | |

| قيمة `Type` | المعنى |
|---|---|
| 1 OpeningBalance | رصيد افتتاحي (بداية التشغيل أو نقل بيانات) |
| 2 PurchaseIn | دخول من فاتورة شراء |
| 3 SaleOut | خروج من فاتورة بيع |
| 4 SaleReturnIn | دخول من مرتجع بيع |
| 5 PurchaseReturnOut | خروج من مرتجع شراء |
| 6 AdjustmentIn / 7 AdjustmentOut | تعديل يدوي بسبب (تالف، فقد، تصحيح) |
| 8 StocktakeIn / 9 StocktakeOut | تسوية جرد |
| 10 TransferIn / 11 TransferOut | نقل بين البضاعة والمخزون |

**فهارس:** `(VariantId, CreatedAtUtc)`، و`(SourceType, SourceId)`، و`(BranchId, CreatedAtUtc)`.
**الحماية:** الحارس يرفض `UPDATE` و`DELETE` من التطبيق، ويُضاف `DENY UPDATE, DELETE` لحساب التشغيل في `docs/deploy/sql/01-app-login.sql`.

### 4.14 `ProductUnits` — القطع ذات الرقم التسلسلي (IMEI / Serial) — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| VariantId | int FK | لا | متغير تابع لمنتج `IsSerialTracked = 1` |
| BranchId | int FK | لا | |
| Location | tinyint | لا | 1=Goods، 2=Storage |
| Serial1 | nvarchar(40) | لا | IMEI 1 أو Serial |
| Serial2 | nvarchar(40) | نعم | IMEI 2 (الأجهزة ثنائية الشريحة) |
| Condition | tinyint | لا | 1=New, 2=Used |
| Status | tinyint | لا | 1=InStock, 2=Sold, 3=ReturnedToSupplier, 4=Defective, 5=WrittenOff |
| UnitCost | decimal(18,4) | لا | سعر الشراء الفعلي لهذه القطعة |
| ConditionNotes | nvarchar(500) | نعم | حالة الجهاز المستعمل (خدوش، البطارية، الملحقات) |
| PurchaseLineId | bigint | نعم | سطر الشراء (FK في المجموعة 3) |
| SaleLineId | bigint | نعم | سطر البيع (FK في المجموعة 4) |
| SoldAtUtc | datetime2 | نعم | |
| WarrantyEndsAtUtc | datetime2 | نعم | يُحسب من تاريخ البيع و`WarrantyDays` |
| Auditable | | | |

**قيود:**
- `Serial1` فريد على الجدول، و`Serial2` فريد (Filtered `NOT NULL`)، ولا يُسمح بأن يساوي أي رقم مثيله في العمودين (فحص من التطبيق).
- IMEI من 15 رقماً يُتحقق منه بخوارزمية Luhn.
- الجهاز المباع ثم المشترى مرة أخرى (من عميل أو فرد) يُعاد تفعيل نفس الصف: `InStock` و`Used` وتكلفة جديدة، مع حركة جديدة.

### 4.15 `StockCounts` — جلسات الجرد — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| BranchId | int FK | لا | |
| Location | tinyint | لا | 1=Goods، 2=Storage |
| Number | nvarchar(20) | لا | من `DocumentSequences` (نوع جديد `StockCount`، بادئة `SC`) |
| Scope | tinyint | لا | 1=Full، 2=Category، 3=Selected |
| CategoryId | int FK | نعم | عند الجرد الجزئي بالفئة |
| Status | tinyint | لا | 1=Counting, 2=Posted, 3=Cancelled |
| StartedAtUtc / StartedById | | لا | |
| PostedAtUtc / PostedById | | نعم | |
| Notes | nvarchar(500) | نعم | |
| Auditable | | | |

**قيود:** جلسة جرد واحدة مفتوحة (`Status = 1`) لكل `(BranchId, Location)`، والجلسة المعتمدة لا تُعدَّل (حارس على غرار `ClosedShiftGuard`).

### 4.16 `StockCountLines` — بنود الجرد

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| StockCountId | int FK | لا | |
| VariantId | int FK | لا | فريد مع `StockCountId` |
| SystemQuantity | int | لا | رصيد النظام لحظة بدء الجرد (لقطة) |
| CountedQuantity | int | نعم | `NULL` حتى يُعدّ المنتج |
| CountedAtUtc / CountedById | | نعم | |
| Reason | nvarchar(300) | نعم | **إلزامي** عند وجود فرق قبل الاعتماد |

**البنود تُنشأ كلها عند بدء الجرد** لكل متغير داخل النطاق (كل الفرع، أو الفئة، أو المنتجات المختارة)، وكل متغير له بند في جرد مفتوح **مجمَّد** (القاعدة 21). الفرق = `CountedQuantity − SystemQuantity` (محسوب ولا يُخزَّن). العزل عبر `StockCount` الأب.
**فهرس:** `(VariantId, StockCountId)` للتحقق السريع من التجميد.

### 4.17 `StockCountUnits` — القطع التي تم مسحها في الجرد (للمتابعة بالرقم التسلسلي)

| العمود | النوع | ملاحظات |
|---|---|---|
| StockCountLineId | bigint FK | PK مركّب |
| ProductUnitId | bigint FK | PK مركّب |
| ScannedAtUtc | datetime2 | |

القطع `InStock` لهذا المتغير التي لم تُمسح تُعتبر مفقودة عند الاعتماد.

### 4.18 `ImportBatches` — دفعات الاستيراد من Excel — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| Kind | tinyint | لا | 1=ProductsAndOpeningStock |
| FileName | nvarchar(260) | لا | |
| FileHash | nvarchar(64) | لا | SHA-256 لمنع رفع نفس الملف مرتين |
| Status | tinyint | لا | 1=Previewed, 2=Applied, 3=Failed, 4=Discarded |
| BranchId | int FK | لا | الفرع الذي يدخل فيه الرصيد |
| TotalRows / ValidRows / ErrorRows | int | لا | |
| ReportJson | nvarchar(max) | نعم | تقرير التحقق (رقم الصف والخطأ) |
| AppliedAtUtc / AppliedById | | نعم | |
| Auditable | | | |

**قيد:** فريد على `(FileHash, BranchId)` للدفعات `Applied`.

> **تنبيه نقص الكمية (SHP-35) وتقارير المنتجات (SHP-37):** لا جداول جديدة. هي استعلامات على `StockLevels` و`StockMovements` (البضاعة أقل من `ReorderLevel`، والراكد = لا توجد `SaleOut` خلال مدة محددة). وتقارير الأكثر والأقل مبيعاً تكتمل بعد المجموعة 4.

---

## 5. قواعد العمل

**المنتجات والخصائص والمتغيرات**
1. كل منتج له متغير افتراضي واحد على الأقل، ويُنشأ تلقائياً مع المنتج (بلا خصائص).
2. الصاحب يضيف الخصائص وقيمها (لون، مقاس، موديل، سعة...) بصلاحية `VariantAttributes.Manage`، وتُعطَّل ولا تُحذف، وتعطيل خاصية أو قيمة لا يمس المتغيرات القائمة ويمنع استخدامها في متغيرات جديدة.
3. المنتج يحدد خصائصه (`ProductOptions`) بحد أقصى 6، **ويُسمح بتغيير الخصائص فقط ما دام للمنتج متغير واحد فقط**، وإلا يُرفض بـ 409.
4. لا يتكرر متغير بنفس تركيبة القيم في المنتج الواحد (`AttributesKey`).
5. السكانر يبحث في `ProductCodes` فقط ويرجع متغيراً واحداً، والبحث بالاسم على `SearchText` (جزء من الاسم يكفي، يشمل قيم الخصائص).
6. لا يُحذف منتج أو متغير له حركة، يُعطَّل فقط.
7. تغيير `SalePrice` أو `MinSalePrice` يتطلب `Products.ChangePrice` ويُسجَّل في `ActivityLogs` بالقيمة القديمة والجديدة.
8. فئة ذات منتجات لا تُحذف، وتغيير أب الفئة لا يسمح بدورة.

**المخزون**
9. **البيع بالسالب للصاحب فقط:** الأصل أن البيع من البضاعة لا يتجاوز المتاح (`Quantity − ReservedQuantity`). والصاحب وحده، بصلاحية `Sales.SellBeyondStock` (للصاحب فقط)، يبيع بما يتجاوز الرصيد، مع **سبب إلزامي**، فتصير الكمية سالبة وتُعلَّم الحركة `IsNegativeOverride`. شروطه:
    - للبضاعة فقط، لا للمخزون، ولا للقطع ذات IMEI/Serial (لا بد من قطعة موجودة).
    - تكلفة الوحدة وقتها = متوسط الفرع، فإن كان صفراً فآخر سعر شراء، وإلا تُعلَّم `CostUnknown`.
    - الحجز للموقع لا يتجاوز المتاح أبداً (حتى للصاحب).
    - يُسجَّل في `ActivityLogs`، ويظهر تقرير بالمنتجات المباعة بالسالب.
10. **التزامن بقفل الصف:** كل عملية تغيّر رصيداً تفتح معاملة وتقفل الصفوف المعنية (`UPDLOCK, HOLDLOCK` عبر `IStockRowLock` على نمط `IUserLock`)، ثم تقرأ وتتحقق وتعدّل بـ EF العادي وتكتب الحركة في المعاملة نفسها. عند لمس أكثر من صف تُقفل بترتيب ثابت (`VariantId` ثم `BranchId` ثم البضاعة ثم المخزون ثم تكلفة الفرع، وتكلفة الشركة **آخراً**) لتفادي الـ deadlock. لا `ExecuteUpdate` ولا SQL مباشر على الرصيد. النتيجة: 50 عملية متوازية على آخر 10 قطع تُباع منها 10 فقط (لغير الصاحب).
11. المخزون (`StorageLevels`) لا يُباع منه إطلاقاً ولا يُحجز، والنقل بينه وبين البضاعة يُنشئ حركتين مرتبطتين بـ `TransferGroupId` ويتطلب `Stock.Transfer`.
12. أي تعديل يدوي للكمية يتطلب `Stock.Adjust` وسبباً، ويُنشئ حركة ويُسجَّل في `ActivityLogs`.
13. لا يُعدَّل رصيد بتحديث مباشر على جداول الأرصدة من أي خدمة غير `IStockService`.
14. حجز الموقع: `ReservedQuantity` يزيد عند الطلب المعلق، والتأكيد يخصم `Quantity` ويفك الحجز، والرفض يفك الحجز فقط. واجهات الحجز والفك تُبنى الآن في `IStockService` وتُستهلك في المجموعة 9، ولا حجز على متغير مجمَّد بجرد.
15. `IsSerialTracked`: لكل قطعة صف في `ProductUnits`، والكمية = عدد القطع `InStock` في نفس (متغير، فرع، مكان)، وتُختبر هذه المعادلة.
16. نقاط الدخول المعرّضة لإعادة المحاولة (`adjust` و`transfer` وما شابه) عليها `[Idempotent]`، و`IStockService` نفسها لا تفتح معاملة مستقلة عن معاملة المستدعي حين تُستدعى من الشراء أو البيع (المجموعتان 3 و4).

**التكلفة (متوسط مرجح لكل فرع، وتكلفة الشركة مجمَّعة)**
17. عند `PurchaseIn` أو `OpeningBalance` لمتغير غير مُتابَع بالرقم التسلسلي، في فرع ما:
    `AverageCost الجديد = (كمية الفرع الحالية × AverageCost الفرع + كمية الدخول × تكلفة الدخول) ÷ (كمية الفرع الحالية + كمية الدخول)`
    وكمية الفرع = البضاعة + المخزون في هذا الفرع. والتقريب بـ `Money` إلى 4 خانات.
    **مثال:** 10 قطع بـ 50 ثم 10 بـ 70 في نفس الفرع → المتوسط 60.0000.
    وإن كانت كمية الفرع الحالية صفراً أو سالبة فالمتوسط الجديد = تكلفة الدخول.
    الحساب دالة صرفة في Domain (`WeightedAverageCost`) بدون قاعدة بيانات.
18. **تكلفة الشركة مخزَّنة** في `VariantCosts`: تُعاد في نهاية كل معاملة مخزنية بعد قفل صفها، من كل فروع المتغير: `Σ(max(كمية الفرع،0) × متوسط الفرع) ÷ Σ max(كمية الفرع،0)`، فتكون قراءة المعاملة التالية لحالة معتمدة من السابقة. وإن كان مجموع الأوزان صفراً تبقى القيمة كما هي، إلا عند `PurchaseIn` أو `OpeningBalance` فتساوي تكلفة الدخول. ويجب أن تتطابق دائماً مع المعادلة (يفحصها اختبار).
19. البيع يأخذ متوسط **فرع البيع** وقتها ويُخزَّن في الحركة وسطر الفاتورة، فلا يتغير ربح فاتورة قديمة. والنقل بين البضاعة والمخزون في الفرع نفسه لا يغيّر المتوسط.
20. القطع ذات IMEI/Serial تُحسب بتكلفتها الفعلية (`ProductUnits.UnitCost`) ولا يُستخدم المتوسط لها. ومرتجع البيع يعيد الكمية بتكلفة سطر الفاتورة الأصلي ويُعاد حساب المتوسط. والدخول بتكلفة 0 مسموح فقط لـ `OpeningBalance`، وتكلفة الشراء السالبة مرفوضة.

**الجرد (مع تجميد البيع)**
21. **التجميد:** بمجرد بدء جرد، كل متغير له بند فيه يُجمَّد في هذا الفرع والمكان: يُرفض عليه كل حركة (بيع، شراء، تعديل، نقل، حجز) بالخطأ `stock_frozen_by_count`، ما عدا حركات الجرد نفسه. القراءة والبحث متاحان. **الجرد الكامل يجمّد بيع كل منتجات الفرع**، فيُنصح به بعد الإغلاق أو يُستعاض عنه بجرد بالفئة أو بالمنتجات المختارة.
22. بدء الجرد ينشئ بنوداً لكل متغير في النطاق بلقطة `SystemQuantity`، ولا يُعتمد الجرد قبل عدّ كل البنود (`CountedQuantity` غير فارغ، والصفر صريح).
23. الاعتماد يتطلب `Stocktake.Approve`، وسبباً لكل فرق، ويتحقق أن الرصيد الحالي = اللقطة (وإلا `stock_changed_during_count`)، وينشئ حركات `StocktakeIn/Out`، ويفك التجميد، وبعده لا تُعدَّل الجلسة ولا بنودها. والإلغاء يفك التجميد بدون حركات.

**الأرقام التسلسلية**
24. لا يُباع جهاز مُتابَع بدون اختيار رقمه، ولا يُباع رقم حالته غير `InStock`.
25. عند البيع يُحدَّث `Status = Sold` و`SoldAtUtc` و`WarrantyEndsAtUtc`.
26. مرتجع بيع الجهاز يعيده `InStock` مع اختيار حالته (جديد أو مستعمل) وملاحظات.

**الصلاحيات والرؤية**
27. تكلفة الشراء ومتوسط التكلفة والأرباح لا تظهر للكاشير (`Products.ViewCost`).
28. موظف الفرع يرى مخزون فرعه فقط (فلتر عام)، والصاحب يرى كل الفروع.

**الاستيراد من Excel (بيانات البرنامج القديم)**
29. خطوتان: **معاينة** (تحقق كامل بدون حفظ، وتقرير بالأخطاء لكل صف)، ثم **اعتماد** على دفعات صغيرة داخل معاملة واحدة. لا يُعتمد ملف فيه أخطاء.
30. أعمدة القالب: اسم المنتج، الفئة، الماركة، **حتى 6 أزواج (الخاصية، القيمة)**، الباركود (وأكواد أخرى)، سعر البيع، الحد الأدنى للبيع، التكلفة، الكمية، حد التنبيه، ومدة الضمان. وللأجهزة: IMEI 1 وIMEI 2 والحالة (جديد/مستعمل) في **صف لكل قطعة**.
31. مطابقة الصف: لو الكود موجود يُحدَّث المتغير الحالي (بدون تكرار)، وإلا يُنشأ منتج ومتغير. والفئات والماركات والخصائص والقيم الناقصة تُنشأ بعد موافقة صريحة في المعاينة.
32. الرصيد يدخل كحركة `OpeningBalance` في **البضاعة** بتكلفة الصف، ويُضبط متوسط الفرع من التكلفة المدخلة.
33. لا يتراجع الاستيراد بحذف الحركات (الدفتر للإضافة فقط)، فالتصحيح بحركات تعديل مع سبب. ولذلك تكون المعاينة إلزامية.
34. سجل النشاط يسجّل **حدثاً واحداً للدفعة** (الملف وعدد الصفوف) وليس حدثاً لكل صف.
35. مكتبة قراءة Excel: **ClosedXML** (ترخيص MIT). الحد الأقصى للملف 5 MB و20,000 صف.

**الحركة والتقارير بالقسم** (طلب صاحب المحل)
36. `GET stock/movements` و`GET stock/movements/summary` و`GET stock` و`GET stock/low` تقبل `categoryId` وتشمل **القسم وكل أقسامه الفرعية** (مقارنة `Categories.Path`)، مع فلاتر الفرع والمكان (بضاعة/مخزون) ونوع الحركة والمتغير والفترة. القسم المعتمد هو **القسم الحالي للمنتج** وقت الاستعلام.
37. الملخص يرجع لكل نوع حركة: عدد الحركات ومجموع الكمية (داخل وخارج)، والقيمة (الكمية × التكلفة) لمن يملك `Products.ViewCost`، ويمكن تجميعه حسب القسم الفرعي المباشر أو حسب اليوم.
38. الفترة تُمرَّر `fromUtc/toUtc` أو اختصاراً (`today` و`week` و`month` و`year`) تحسبه `IBusinessCalendar` بتوقيت القاهرة وبداية اليوم التجاري (الأسبوع يبدأ السبت). وتُعاد استخدام نفس التصفية في تقارير الحركة والأرباح بالقسم في المجموعتين 4 و5.

---

## 6. التعديلات على كود المجموعة 1

### أ) تعديلات إلزامية قبل بناء المجموعة 2 (المرحلة 0)

| # | الملف | التعديل | السبب |
|---|---|---|---|
| 0.1 | `Persistence/Interceptors/AuditInterceptor.cs` | تحويل `Remove()` على كيان `ISoftDelete` إلى حذف منطقي (`IsDeleted` و`DeletedAtUtc`) | بند مفتوح في `PROJECT-STATE`، والمجموعة 2 تضيف أربعة جداول بحذف منطقي |
| 0.2 | `Domain/Common/IAppendOnly.cs` (جديد) و`Persistence/Interceptors/AppendOnlyGuard.cs` | تعميم الحارس بعلامة `IAppendOnly` تُطبَّق على `ActivityLog` و`StockMovement` | حماية دفتر الحركة كسجل النشاط |
| 0.3 | `docs/adr/0006-stock-concurrency-row-lock.md` | توثيق قرار قفل الصف بدل `ExecuteUpdate` | القاعدة 10 |
| 0.4 | `Application/Time/BusinessCalendar.cs` و`Infrastructure/DependencyInjection.cs` | تسجيل `IBusinessCalendar` وربطه بإعداد `BusinessDayStartHour` | بند مفتوح في `PROJECT-STATE`، ويحتاجه ملخص الحركة بالفترة (القاعدة 38) |

### ب) تعديلات ضمن خطوات المجموعة

| الملف | التعديل |
|---|---|
| `Domain/Numbering/DocumentType.cs` | إضافة `ProductCode = 8` و`StockCount = 9` |
| `Application/Numbering/DefaultDocumentSequences.cs` | بادئة `StockCount = SC`، و`ProductCode` برقم فقط (بلا تنسيق شرطة) |
| `Infrastructure/Persistence/Seeding/DatabaseSeeder.cs` | التسلسلات الناقصة **لكل الفروع** (حالياً الفرع الرئيسي فقط)، وخصائص ابتدائية (اللون، المقاس، الموديل، السعة) **فقط عندما يكون جدول الخصائص فارغاً** |
| `Application/Authorization/PermissionCatalog.cs` | مطابقة الصلاحيات أدناه، وإضافة الناقص فقط |
| `Application/Activity/ActivityActions.cs` و`ActivityEntityTypes.cs` | إجراءات وأنواع كيانات المنتجات والمخزون والجرد والاستيراد |
| `Application/Common/ErrorCodes.cs` و`ValidationMessages.cs` | أكواد الأخطاء ورسائلها بالعربية (منها `stock_frozen_by_count` و`stock_changed_during_count`) |
| `Infrastructure/Persistence/AppDbContext.cs` و`Application/Abstractions/IAppDbContext.cs` | `DbSet`s والفلاتر الجديدة |
| `docs/deploy/sql/01-app-login.sql` | `DENY UPDATE, DELETE` على `StockMovements` |
| `tests/.../PermissionCatalogTests.cs` | تحديث عدد الصلاحيات وقائمة صلاحيات الصاحب (`Imports.Run` و`Sales.SellBeyondStock`) |
| `docs/PROJECT-STATE.md` و`docs/erd/ERD-02` | في الإغلاق |

### ج) الصلاحيات المطلوبة (نطاق Desktop)

> الكتالوج الحالي 140 صلاحية، ويُرجَّح أن أغلبها موجود. تُراجَع على `PermissionCatalog.cs` وتُضاف الناقصة فقط.

| الكود | المعنى | Owner فقط؟ |
|---|---|---|
| `Products.View/Create/Update/Delete` | إدارة المنتجات والمتغيرات والأكواد | لا |
| `Products.ChangePrice` | تعديل سعر البيع والحد الأدنى | لا |
| `Products.ViewCost` | رؤية التكلفة والأرباح | لا |
| `Products.Print` | طباعة الباركود (كان `PrintLabels` في الإصدار 4) | لا |
| `Categories.View/Create/Update/Delete`، `Brands.View/Create/Update/Delete` | الفئات والماركات | لا |
| `VariantAttributes.View/Manage` | خصائص المتغيرات وقيمها | لا |
| `Stock.View` | رؤية الأرصدة والدفتر | لا |
| `Stock.Adjust` | تعديل يدوي للكمية | لا |
| `Stock.Transfer` | النقل بين البضاعة والمخزون | لا |
| `Stocktake.View/Create/Approve` | الجرد واعتماده (كان `StockCount.*` في الإصدار 4) | لا |
| `SerialUnits.View/Manage` | الأرقام التسلسلية | لا |
| `Reports.Products` | تقارير المنتجات | لا |
| `Imports.Run` | استيراد من Excel واعتماده | **نعم** |
| `Sales.SellBeyondStock` | البيع بما يتجاوز الرصيد (يُستخدم في المجموعة 4) | **نعم** |

---

## 7. القرارات

### القرارات المعتمدة (من صاحب المشروع)

| # | القرار | المعتمد | الأثر على التصميم |
|---|---|---|---|
| 1 | نموذج المنتج | **منتج ← متغيرات (SKU)** | كل شيء على `VariantId` |
| 2 | خصائص المتغير | **مرنة يضيفها الصاحب** | جداول `VariantAttributes` و`VariantAttributeValues` و`ProductOptions` و`ProductVariantValues` وبصمة `AttributesKey` بدل ثلاثة أعمدة ثابتة |
| 3 | الأسعار والكتالوج | **عامة لكل الفروع**، والمخزون لكل فرع | الكتالوج بلا فلتر فرع |
| 4 | البيع بالسالب | **مسموح للصاحب فقط بصلاحية خاصة** | `Sales.SellBeyondStock`، وإزالة `CHECK (Quantity >= 0)` من البضاعة، و`IsNegativeOverride` و`CostUnknown` |
| 5 | البضاعة والمخزون | **جدول مخزون منفصل** | `StockLevels` و`StorageLevels` |
| 6 | متوسط التكلفة | **لكل فرع، وتكلفة الشركة (الاثنان، وكلاهما مخزَّن)** | `VariantBranchCosts` و`VariantCosts`، وتحديث الثانية في نهاية كل معاملة تحت قفل صفها |
| 7 | الجرد أثناء البيع | **تجميد البيع على المنتج أثناء الجرد** | بنود تُنشأ عند البدء، وخطأ `stock_frozen_by_count`، وحذف `NeedsRecount` |
| 8 | الأكواد | **تُعطَّل ولا تُحذف، ولا يُعاد استخدامها** | كما هو |
| 9 | تزامن المخزون | **قفل صف داخل معاملة** (`IStockRowLock`) | كما هو |
| 10 | `Imports.Run` | **للصاحب فقط** | كما هو |
| 11 | الكود الداخلي | **`EK` + 8 أرقام** (`EK00000001`) | كما هو |

**قرارات تقنية سأطبقها ما لم تعترض:** إصلاح الحذف المنطقي في `AuditInterceptor` (0.1)، وتعميم حارس الإضافة فقط (0.2)، وتسلسلات الترقيم لكل الفروع.

### تفاصيل أكّدتَها

| # | التفصيل | المعتمد |
|---|---|---|
| أ | جدول المخزون المنفصل (قرار 5) | جدولا رصيد منفصلان (`StockLevels` و`StorageLevels`) مع **دفتر حركة واحد** (`Location`) وجدول تكلفة فرع واحد |
| ب | التكلفة (قرار 6) | تكلفة الفرع **وتكلفة الشركة، وكلتاهما مخزَّنتان** (`VariantBranchCosts` و`VariantCosts`) |
| ج | التجميد (قرار 7) | الجرد الكامل يجمّد **كل** منتجات الفرع وكل الحركات (وليس البيع فقط) حتى الاعتماد أو الإلغاء |
| د | البيع بالسالب (قرار 4) | للبضاعة فقط، وسبب إلزامي، لا يشمل المخزون ولا الأجهزة بـ IMEI، والحجز للموقع لا يتجاوز المتاح حتى للصاحب |
| هـ | الخصائص (قرار 2) | **حد أقصى 6 خصائص لكل منتج** (بدل 4)، وتغييرها مسموح ما دام للمنتج متغير واحد فقط، وخصائص ابتدائية (اللون، المقاس، الموديل، السعة) تُزرع مرة واحدة عند فراغ الجدول |

### طلب جديد من صاحب المحل
**الحركة بالقسم:** يريد أن يختار قسماً (مثل «التليفونات») ويرى حركته فقط. أُضيفت التصفية بالقسم مع الأقسام الفرعية على دفتر المخزون وملخص الحركة (القواعد 36 إلى 38، والعمود `Categories.Path`)، وتُستخدم نفسها في تقارير الحركة والأرباح لاحقاً.

**أسئلة العميل (أُجيبت):**
1. نقل بيانات المنتجات والأرصدة من البرنامج القديم: **نعم** → الاستيراد من Excel.
2. ضريبة القيمة المضافة والفواتير الإلكترونية: **لا** → لا حقول ضريبة في هذه المجموعة ولا في المبيعات. إعداد `TaxEnabled` يبقى `false`، وخيار «السعر شامل الضريبة» في الملصق غير مستخدم. ولو احتاج العميل ضريبة لاحقاً فهو تغيير كبير، فيُخطَّط له كمرحلة مستقلة.

---

## 8. خطة التنفيذ (بعد التأكيد)

نفس أسلوب المجموعة 1: **Pull Request لكل مرحلة**، وكل خطوة بناء نظيف (Warnings أخطاء) واختبارات خضراء ثم commit مستقل. التقدير تقريبي (≈ 17–22 يوم عمل للمجموعة).

### المرحلة 0 — تجهيز الأساس (≈ نصف يوم إلى يوم)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| 0.1 | الحذف المنطقي | `Remove()` على `ISoftDelete` يتحول إلى حذف منطقي في `AuditInterceptor`، مع اختبارات وحدات وتكامل | `fix(infra): soft delete on remove` |
| 0.2 | `IAppendOnly` | علامة في Domain، وتعميم `AppendOnlyGuard`، واختبارات | `refactor: generalize append-only guard` |
| 0.3 | ADR | `docs/adr/0006-stock-concurrency-row-lock.md` | `docs: adr stock locking` |
| 0.4 | `IBusinessCalendar` | تسجيله في DI وربطه بـ `BusinessDayStartHour` مع اختبارات | `feat: wire business calendar` |

### المرحلة A — الكيانات (≈ يوم)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| A1 | الـ Enums والكيانات | `Domain/Catalog/` (Category, Brand, Product, ProductOption, VariantAttribute, VariantAttributeValue, ProductVariant, ProductVariantValue, ProductCode, `CatalogEnums.cs`)، `Domain/Inventory/` (StockLevel, StorageLevel, VariantBranchCost, VariantCost, StockMovement, ProductUnit, StockCount, StockCountLine, StockCountUnit, `InventoryEnums.cs`)، `Domain/Imports/ImportBatch.cs` | `feat(domain): catalog and inventory entities` |
| A2 | القواعد الصرفة | `WeightedAverageCost` (مع حالات الكمية الصفرية والسالبة)، وفحص IMEI (Luhn)، وتطبيع نص البحث العربي، وبناء `AttributesKey`، مع اختبارات وحدات | `feat(domain): inventory rules` |

### المرحلة B — القاعدة (≈ يوم)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| B1 | الإعدادات | `Persistence/Configurations/CatalogConfigurations.cs` و`InventoryConfigurations.cs` و`ImportConfigurations.cs` (القيود والفهارس والـ CHECK)، و`DbSet`s في `AppDbContext` و`IAppDbContext`، وفلاتر الفروع | `feat(infra): catalog and inventory mapping` |
| B2 | الـ Migration | `AddCatalogAndInventory`، وفحص سكريبت SQL | `feat(infra): catalog and inventory migration` |
| B3 | الأنواع والتسلسلات | `DocumentType` و`DefaultDocumentSequences` و`DatabaseSeeder` (كل الفروع، والخصائص الابتدائية عند الفراغ)، وحارس الجرد المعتمد | `feat: sequences and starter attributes` |
| B4 | الصلاحيات | مطابقة `PermissionCatalog` وتحديث اختبارها (`Imports.Run` و`Sales.SellBeyondStock` للصاحب) | `feat(app): catalog and inventory permissions` |

### المرحلة C — الكتالوج (≈ 3–4 أيام)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| C1 | الفئات والماركات | `Application/Catalog/` (Errors, Requests, Details, Reader, Service, Snapshot)، و`CategoriesController` و`BrandsController` و`Catalog/CatalogRegistration.cs`، واختبارات | `feat: categories and brands` |
| C2 | الخصائص | إدارة الخصائص وقيمها وتعطيلها، و`VariantAttributesController` | `feat: variant attributes` |
| C3 | المنتجات والمتغيرات | إنشاء المنتج مع متغيره الافتراضي وخصائصه (`ProductOptions`)، وإضافة وتعديل المتغيرات بقيمها، ومنع التكرار، والأسعار بـ `Products.ChangePrice`، وإخفاء التكلفة عمن لا يملك `Products.ViewCost`، والقائمة والبحث والتصفية | `feat: products and variants` |
| C4 | الأكواد | إضافة وتعطيل الأكواد، وتوليد الكود الداخلي (`EK` + 8 أرقام)، و`GET variants/lookup?code=` و`variants/search?q=` | `feat: product codes and lookup` |

### المرحلة D — قلب المخزون (≈ 4–5 أيام)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| D1 | القفل | `IStockRowLock` في Application وتنفيذه في `Infrastructure/Persistence/StockRowLock.cs` | `feat(infra): stock row lock` |
| D2 | `IStockService` | الدخول (`PurchaseIn`، `OpeningBalance`)، والخروج (`SaleOut` مع البيع بالسالب للصاحب)، والمرتجعات، والتعديل، والنقل بين البضاعة والمخزون، والحجز والفك، وتحديث متوسط الفرع وتكلفة الشركة المخزَّنة (آخر المعاملة تحت قفل صفها)، وفحص التجميد، وكل حركة في المعاملة نفسها | `feat: stock service` |
| D3 | الـ Endpoints | `GET stock`، `GET variants/{id}/movements`، `POST stock/adjust`، `POST stock/transfer` (مع `[Idempotent]`)، `GET stock/low`، و`GET stock/movements` و`GET stock/movements/summary` (بالقسم والفترة)، وتكلفة الفرع والشركة لمن يملك `Products.ViewCost` | `feat: stock endpoints` |
| D4 | التزامن | اختبار 50 عملية متوازية على آخر 10 قطع (يُباع 10)، وأخرى على التعديل والنقل، وشراء متزامن من فرعين لنفس المتغير (تكلفة الشركة) | `test: stock concurrency` |

### المرحلة E — الأرقام التسلسلية (≈ 2 يوم)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| E1 | الخدمة | الإضافة (رصيد افتتاحي)، والبحث بالرقم، والحالات، وإعادة التفعيل، وربطها بـ `IStockService` | `feat: serial units` |
| E2 | الـ Endpoints | `GET serial-units`، `GET serial-units/lookup?serial=`، `POST variants/{id}/serial-units`، `PUT serial-units/{id}` | `feat: serial unit endpoints` |

### المرحلة F — الجرد (≈ 2 يوم)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| F1 | بدء الجرد والتجميد | الإنشاء بنطاق (كامل/فئة/مختار) ولقطة الأرصدة، وفحص التجميد في `IStockService`، والإلغاء | `feat: stock counts and freeze` |
| F2 | العد والاعتماد | إدخال العد ومسح القطع، والاعتماد بحركات التسوية وسبب إلزامي، وقفل الجلسة، وفك التجميد | `feat: stock count posting` |

### المرحلة G — الاستيراد (≈ 3 أيام)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| G1 | القالب والقراءة | `ClosedXML` في `Infrastructure/Imports/`، وواجهة `IProductSheetReader` في Application، وقالب Excel بأزواج الخصائص | `feat: excel template and reader` |
| G2 | المعاينة والاعتماد | التحقق الكامل، `ImportBatches`، الاعتماد على دفعات، `Imports.Run`، والتقارير، وحد الملف | `feat: product import` |

### المرحلة H — الإغلاق (≈ يوم)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| H1 | الملصق | `GET variants/{id}/label-data?copies=` | `feat: label data` |
| H2 | الجودة والتوثيق | اختبارات البوابات (كل Endpoint محمي، والصلاحيات في الكتالوج)، `DENY` على `StockMovements` في سكريبت SQL، تحديث `PROJECT-STATE` و`ERD-02` و`ENV.md` إن لزم | `docs: group 2 complete` |

### مسارات الـ Endpoints

| المجال | المسارات |
|---|---|
| الفئات | `GET/POST /api/v1/categories`، `PUT/DELETE /api/v1/categories/{id}` (شجرة في الرد) |
| الماركات | `GET/POST /api/v1/brands`، `PUT/DELETE /api/v1/brands/{id}` |
| الخصائص | `GET/POST /api/v1/variant-attributes`، `PUT /api/v1/variant-attributes/{id}`، `POST /api/v1/variant-attributes/{id}/values`، `PUT /api/v1/variant-attribute-values/{id}` |
| المنتجات | `GET /api/v1/products` (بحث، فئة، ماركة، نطاق سعر، نشط، صفحات)، `GET/POST/PUT /api/v1/products/{id}`، `PUT /api/v1/products/{id}/options` |
| المتغيرات | `POST /api/v1/products/{id}/variants`، `PUT /api/v1/variants/{id}` |
| الأكواد | `POST /api/v1/variants/{id}/codes`، `POST /api/v1/codes/{id}/deactivate`، `GET /api/v1/variants/lookup?code=`، `GET /api/v1/variants/search?q=` |
| المخزون | `GET /api/v1/stock` (البضاعة والمخزون بمعامل `location`)، `GET /api/v1/variants/{id}/movements`، `POST /api/v1/stock/adjust`، `POST /api/v1/stock/transfer`، `GET /api/v1/stock/low`، `GET /api/v1/stock/movements` و`GET /api/v1/stock/movements/summary` (بمعاملات `categoryId` و`branchId` و`location` و`type` و`variantId` و`fromUtc/toUtc` أو `period`) |
| الأرقام التسلسلية | `GET /api/v1/serial-units?q=`، `GET /api/v1/serial-units/lookup?serial=`، `POST /api/v1/variants/{id}/serial-units`، `PUT /api/v1/serial-units/{id}` |
| الجرد | `POST/GET /api/v1/stock-counts`، `GET /api/v1/stock-counts/{id}`، `PUT /api/v1/stock-counts/{id}/lines`، `POST /api/v1/stock-counts/{id}/post`، `POST /api/v1/stock-counts/{id}/cancel` |
| الملصق | `GET /api/v1/variants/{id}/label-data?copies=` |
| الاستيراد | `GET /api/v1/imports/template`، `POST /api/v1/imports/products/preview` (رفع الملف)، `POST /api/v1/imports/{id}/apply`، `GET /api/v1/imports`، `GET /api/v1/imports/{id}` |

> الدخول والخروج المخزني الذي يستدعيه الشراء والبيع **خدمة داخلية** (`IStockService`) تُستدعى من المجموعتين 3 و4، وليس endpoint عاماً.

---

## 9. اختبارات القبول

| الاختبار | المتوقع |
|---|---|
| `Remove()` على فئة أو ماركة | حذف منطقي، والسجل يبقى والفلتر يخفيها |
| تعديل أو حذف صف في `StockMovements` | يرفضه الحارس |
| متغيران بنفس تركيبة الخصائص في منتج | 409 |
| تغيير خصائص منتج له أكثر من متغير | 409 |
| تعطيل خاصية مستخدمة | المتغيرات القائمة تبقى، ويُمنع استخدامها في جديد |
| كود مكرر على متغيرين | 409 |
| السكانر على كود غير نشط / غير موجود | 404 |
| بيع كمية أكبر من المتاح لغير الصاحب | مرفوض والرصيد كما هو |
| الصاحب يبيع أكثر من المتاح بسبب | ينجح، الكمية سالبة، `IsNegativeOverride`، وسجل نشاط |
| الصاحب يبيع من المخزون أو جهازاً بـ IMEI بلا قطعة | مرفوض |
| حجز للموقع أكبر من المتاح (حتى للصاحب) | مرفوض |
| 50 عملية خصم متوازية على آخر 10 قطع (لغير الصاحب) | يُباع 10 فقط والباقي مرفوض، والرصيد 0 |
| إعادة نفس طلب `adjust` بنفس `Idempotency-Key` | حركة واحدة فقط |
| 10 بـ 50 ثم 10 بـ 70 في فرع | متوسط الفرع 60.0000 |
| نفس المنتج بسعرين مختلفين في فرعين | متوسطان منفصلان، وتكلفة الشركة مجمَّعة بالأوزان |
| شراء على كمية صفرية أو سالبة | المتوسط الجديد = تكلفة الدخول |
| IMEI بخانات خاطئة أو Luhn غير صحيح | 400 |
| IMEI مكرر (حتى كـ IMEI 2) | 409 |
| تعديل كمية بدون سبب / بدون صلاحية | 400 / 403 |
| النقل من المخزون إلى البضاعة | حركتان مرتبطتان والمجموع ثابت، والمتوسط لا يتغير |
| بيع من المخزون | مرفوض (لا يوجد في جدول البضاعة) |
| الكاشير يطلب منتجاً | بدون تكلفة في الرد |
| بدء جرد كامل ثم بيع منتج داخله | `stock_frozen_by_count` |
| جرد بالفئة ثم بيع منتج خارج الفئة | ينجح |
| اعتماد جرد فيه بند غير معدود | مرفوض |
| اعتماد جرد والرصيد تغيّر عن اللقطة | `stock_changed_during_count` |
| إلغاء جرد | يفك التجميد بدون حركات |
| تعديل جلسة جرد معتمدة | مرفوض |
| موظف فرع آخر على مخزون فرع | 404 / لا يظهر له |
| `Quantity = ReservedQuantity` ثم بيع | مرفوض (لا متاح) |
| ملف استيراد فيه صف خاطئ | المعاينة تُظهره، والاعتماد مرفوض |
| رفع نفس الملف مرتين لنفس الفرع | 409 |
| الاستيراد ثم قراءة الرصيد والتكلفة | الكمية = العمود، ومتوسط الفرع = التكلفة المدخلة |
| صف IMEI مكرر داخل الملف أو في القاعدة | خطأ في المعاينة |
| تكلفة الشركة المخزَّنة بعد حركات في فرعين | تساوي المتوسط المرجح لأرصدة الفرعين (تطابق المعادلة) |
| شراء متزامن من فرعين لنفس المتغير | تكلفة الشركة النهائية صحيحة بلا تعارض |
| ملخص الحركة بقسم رئيسي | يشمل منتجات أقسامه الفرعية فقط ولا يشمل غيره |
| نقل منتج إلى قسم آخر | تظهر حركته بالقسم الجديد وتُحدَّث `Path` |
| ملخص الحركة بالفترة (اليوم / الشهر) | الحدود بتوقيت القاهرة حسب `BusinessDayStartHour` |
| خاصية سابعة على منتج | مرفوضة (الحد 6) |
| تسلسلات `ProductCode` و`StockCount` | موجودة لكل الفروع بعد الـ Seeder |
| الخصائص الابتدائية | تُزرع مرة عند الفراغ، ولا تعود بعد حذف الصاحب لها |
| كل Endpoint جديد | محمي بصلاحية موجودة في الكتالوج (اختبار آلي) |
| رسائل التحقق الجديدة | بالعربية (اختبار معماري) |

---

## 10. ما تعتمد عليه المجموعات القادمة من هذه المجموعة

| الجدول / الخدمة | يستخدمه |
|---|---|
| `ProductVariants.Id` | بنود فواتير الشراء والبيع والمرتجعات والاستبدال (3، 4) |
| `IStockService` | الشراء (PurchaseIn)، البيع (SaleOut والبيع بالسالب للصاحب)، المرتجعات، الحجز في الموقع (9) |
| `ProductUnits` | الشراء من الأفراد، والبيع، والضمان، والمرتجعات (3، 4) |
| `VariantBranchCosts` و`VariantCosts` | تكلفة البضاعة المباعة وتقارير الأرباح بالفرع وللشركة (5) |
| `StockLevels.ReservedQuantity` | طلبات الموقع (9) |
| `Categories` و`VariantAttributes` | أقسام الموقع وفلاتر الخصائص (9) |
| `Products.*Days` | سياسات الاسترجاع والاستبدال والضمان في المبيعات (4) |
| `DocumentType.ProductCode` / `StockCount` | أكواد المنتجات وأرقام الجرد |

---
## 11. تعديلات التنفيذ (الإصدار 5)

ما اختلف أو اتضح عند التنفيذ عن نص الإصدار 4. القرارات أعلاه تبقى كما هي.

**الصلاحيات الفعلية:** `Stocktake.View/Create/Approve` بدل `StockCount.*`، و`Products.Print` بدل `Products.PrintLabels`، و`Categories.View/Create/Update/Delete` و`Brands.View/Create/Update/Delete` بدل `Manage`. `Imports.Run` للصاحب فقط (`IsOwnerOnly`). باقي الصلاحيات كما في 6ج.

**المسارات:** تسجيل الأرقام التسلسلية `POST /serial-units` ونقلها `POST /serial-units/{id}/move`. الاستيراد `GET imports/template` و`GET imports` و`GET imports/{id}` و`POST imports/preview` و`POST imports/{id}/apply`. بيانات الملصق `GET variants/{id}/label-data?copies=`.

**بيانات الملصق:** الاسم والكود الأساسي الفعّال (وإلا الأقدم) والسعر واسم المتجر، من 1 إلى 500 نسخة (غير ذلك `400 validation_failed`)، بلا التكلفة. متغير بلا كود فعّال يرد `409 variant_has_no_code`. المتغير المعطّل يُطبع.

**الاستيراد:**
- الحدود: ملف حتى 5 ميجابايت و20,000 صف.
- أكواد الخطأ: `file_too_large` و`file_not_excel` و`no_sheet` و`missing_columns` و`duplicate_columns` و`too_many_rows` و`import_already_applied` و`import_not_previewed` و`import_has_errors` و`import_has_missing` و`import_changed`.
- المعاينة تحفظ دفعة بتقريرها وصفوفها (الصفوف فقط إن لم توجد أخطاء)، والاعتماد يعيد التخطيط من قاعدة البيانات.
- الاعتماد يتطلب معاملة يفتحها مرشّح `[Idempotent]`، ومفتاح التكرار يُحسب من الجسم كله.
- الاعتماد المتزامن لنفس الدفعة: يُكتب صف الدفعة أولاً (قفل الصف) ثم تُعاد قراءة حالتها، ومن خسر السباق يرد `import_already_applied`.
- الرصيد الافتتاحي حركة `OpeningBalance` بـ `ImportBatchId`. الأكواد الداخلية `EK` + 8 أرقام.

**الحماية في قاعدة البيانات:** `DENY UPDATE, DELETE` على `StockMovements` (إلى جانب `ActivityLogs`) في `docs/deploy/sql/01-app-login.sql`، ويُفحص عند النشر بحسب `RUNBOOK.md`.

**الجودة:** `Group2GateTests` تثبّت صلاحية كل endpoint في متحكمات المجموعة العشرة وعلامة `[Idempotent]`، إضافة إلى بوابات `PlatformQualityTests` العامة. عدد الاختبارات عند إغلاق المجموعة: 1230 (12 معمارية و284 وحدات و934 تكامل).

**بنود مفتوحة:** `ImportBatch` بلا رمز تزامن، وحلقة محتملة عند نقل فئتين معاً، واسم المحذوف منطقياً يُعدّ ناقصاً في الاستيراد. التفاصيل في `PROJECT-STATE.md`.
