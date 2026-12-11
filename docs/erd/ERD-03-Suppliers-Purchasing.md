# ERD — المجموعة 3: الموردين والمشتريات

> المشروع: Elmahata Store (محل إكسسوارات الموبايلات)
> المرجع: وثيقة المتطلبات v4 + `docs/erd/ERD-01-Foundation.md` + `docs/erd/ERD-02-Products-Inventory.md` + `docs/PROJECT-STATE.md` (بعد إغلاق المجموعة 2: 1230 اختباراً)
> المسار في المستودع: `docs/erd/ERD-03-Suppliers-Purchasing.md`
> الإصدار: **2** (بعد اعتماد القرارات الـ 11 وإجابتي العميل)
> الحالة: **معتمدة للتنفيذ**، وأي تعديل لاحق يُسجَّل في القسم 11.

---

## 0. حزمة السياق للجلسة الجديدة

كل مجموعة في جلسة مستقلة، والجلسة لا ترى الكود. أرسل الملفات بمساراتها الكاملة.

### أ) جلسة مراجعة هذا الـ ERD (تصميم فقط)

| الملف | السبب |
|---|---|
| هذا الملف | موضوع المراجعة |
| `docs/PROJECT-STATE.md` | ما نُفِّذ والبنود المفتوحة |
| `docs/erd/ERD-01-Foundation.md` و`ERD-02-Products-Inventory.md` | الاتفاقيات والجداول المرتبطة |
| `docs/v4.pdf` | المرجع الأعلى للمتطلبات |
| `backend/src/Elmahata.Application/Authorization/PermissionCatalog.cs` | مطابقة الصلاحيات المطلوبة (القسم 6) |

### ب) جلسة التنفيذ (كود الـ Backend)

| الطبقة | الملفات | السبب |
|---|---|---|
| Domain | `Common/*` (الأربعة)، `Numbering/DocumentType.cs`، `Inventory/StockMovement.cs`، `Inventory/ProductUnit.cs`، `Inventory/StockLevel.cs`، `Imports/ImportBatch.cs` وEnums المستودع/الاستيراد | الاتصال بالمخزون والاستيراد |
| Application | `Stock/IStockService.cs`، `StockService.cs`، `StockOperationService.cs`، `StockOperationRequests.cs`، `StockErrors.cs`، `StockLockOrder.cs`، `StockLockTarget.cs`، `StockBranchResolver.cs` | الدخول والخروج المخزني ومتوسط التكلفة |
| Application | `Abstractions/IStockRowLock.cs`، `ISerialLock.cs`، `IUserLock.cs`، `IAppDbContext.cs`، `IActivityLogger.cs` | نمط الأقفال والتسجيل |
| Application | `Idempotency/IdempotencyService.cs` | قواعد `[Idempotent]` ومعاملاته |
| Application | `Numbering/IDocumentNumberService.cs`، `DefaultDocumentSequences.cs`، `DocumentNumberFormat.cs` | ترقيم المشتريات والدفعات |
| Application | `Catalog/ProductService.cs` ونموذج وحدة كاملة (Errors, Requests, Details, Reader, Service, Snapshot) مثل `Terminals/` | أسلوب الخدمات |
| Application | `Imports/ProductImportApplyService.cs`، `ProductImportPlanner.cs`، `ImportModels.cs`، `ImportErrors.cs` | توسيع الاستيراد ليشمل الموردين |
| Application | `Common/Error*.cs`، `Result*.cs`، `ValidationMessages.cs`، `CashAmountAttribute.cs`، `Activity/ActivityActions.cs`، `ActivityEntityTypes.cs` | الأخطاء والتحقق والسجل |
| Infrastructure | `Persistence/AppDbContext.cs`، `StockRowLock.cs`، `SerialLock.cs`، `UserRowLock.cs`، `SaveConflictDetector.cs`، `Interceptors/*`، `Configurations/CatalogConfigurations.cs` و`InventoryConfigurations.cs` | الفلاتر والأقفال وأسلوب الإعدادات |
| Infrastructure | `Persistence/Seeding/DatabaseSeeder.cs`، `Numbering/DocumentNumberService.cs`، `Imports/*`، `DependencyInjection.cs` | الـ Seed والترقيم والتسجيل |
| API | `Controllers/ApiControllerBase.cs`، `StockController.cs`، `ImportsController.cs`، `Idempotency/IdempotencyFilter.cs`، `Stock/StockRegistration.cs`، `Program.cs` | الـ Controllers والتسجيل |
| Tests | `IntegrationTests/Support/*`، اختبارات التزامن في المخزون والأرقام التسلسلية، `Group2GateTests.cs`، `ArchitectureTests/*` | الأساس وقواعد يجب احترامها |
| Deploy | `docs/deploy/ENV.md` و`docs/deploy/sql/01-app-login.sql` | إضافة مفتاح تشفير البيانات الحساسة (`Security__PiiEncryptionKey`) ومراجعة `DENY` |

---

## 1. نطاق المجموعة

| الداخل في المجموعة | الأكواد في الوثيقة |
|---|---|
| إضافة مورد جديد، وحسابات الموردين لكل فرع (إجمالي ما عليك، ما دفعته، المتبقي) | SHP-05، SHP-07 |
| فاتورة الشراء: المنتجات، المورد، الإجمالي، مدفوعة أو آجل | SHP-04 |
| وجهة المنتج (البضاعة أو المخزون)، وسعر البيع وأقل سعر وقت الشراء | SHP-06، SHP-08 |
| الأكواد الجديدة للمنتج الموجود عند الشراء من مورد آخر | SHP-32 |
| دفعات الموردين (جزئية وكاملة) ودفتر حساب المورد | SHP-07 |
| مرتجع الشراء | SHP-09 |
| الشراء من الأفراد (أجهزة مستعملة) مع توثيق بطاقة البائع (رقم وصورة مشفَّرة) | SHP-55 + قرار العميل |
| طرق الدفع (نقدي ومحافظ) | SHP-17 (يُعرَّف هنا لأن الشراء أول من يحتاجه) |
| تصدير حساب المورد Excel وPDF من الخادم (مع إتاحة البيانات للطباعة من الديسكتوب) | SHP-07 |
| استيراد الموردين وأرصدتهم الافتتاحية لكل فرع من Excel | قرار العميل |

**خارج المجموعة:**
- فواتير البيع والعملاء ومصاريف شحن العميل (المجموعتان 4 و7).
- الخزنة والمصاريف وربط الدفعات بدرج الوردية (المجموعة 5): تقرأ هذه المجموعة جدول `SupplierPayments` ولا تعدّله.
- تقارير الأرباح (المجموعة 5).
- شراء الموقع وطلباته (المجموعة 9).

---

## 2. اتفاقيات مطبّقة (كما هي في الكود بعد المجموعتين 1 و2)

| البند | القاعدة |
|---|---|
| المفاتيح | `int IDENTITY` للمعاجم الصغيرة، و`bigint IDENTITY` للمستندات والبنود والدفتر |
| الفلوس | `decimal(18,2)` للمبالغ، و`decimal(18,4)` لتكلفة الوحدة. وكل تقريب عبر `Money` فقط |
| الوقت | عبر `IClock`، والتخزين UTC، وفلاتر الفترات عبر `IBusinessCalendar` (اليوم والأسبوع والشهر والسنة بتوقيت القاهرة) |
| الحذف | الموردون Soft Delete + تعطيل. المستندات لا تُحذف ولا تُعدَّل بعد اعتمادها (إلغاء أو مرتجع فقط) |
| التتبع | `AuditableEntity` تُملأ من `AuditInterceptor` |
| الفرع | سجل المورد (`Suppliers`) عام للشركة، بينما **الأرصدة (`SupplierBranchBalances`) والدفتر (`SupplierEntries`) والفواتير والمرتجعات والدفعات** تطبّق `IBranchOwned` ومعزولة لكل فرع |
| الإضافة فقط | `SupplierEntries` تُضاف لحارس `IAppendOnly` مع `ActivityLogs` و`StockMovements` |
| السجل | كل عملية حساسة (بما فيها عرض بطاقة الفرد) تكتب `ActivityLogs` في نفس `SaveChanges` |
| الأخطاء | `Result` وأكواد `snake_case` في `ErrorCodes`، ورسائل التحقق بالعربية |
| الصلاحيات | `[HasPermission]` والمصدر الوحيد `PermissionCatalog` |
| المسارات | `api/v1/[controller]` بـ kebab-case |
| التكرار | العمليات المالية بـ `POST` عليها `[Idempotent]`، **والخدمة لا تفتح معاملة خاصة** (تستخدم معاملة الفلتر) وتفشل بـ `InvalidOperationException` إن لم توجد |
| الترقيم | `IDocumentNumberService` **في آخر المعاملة** (لتفادي deadlock) |
| ممنوع | `ExecuteUpdate` و`ExecuteDelete` |

---

## 3. المخطط (ERD)

```mermaid
erDiagram
    Suppliers ||--o| SupplierIdentities : "بطاقة الفرد (مشفّرة)"
    Suppliers ||--o{ SupplierBranchBalances : "رصيد كل فرع"
    Branches ||--o{ SupplierBranchBalances : ""
    Suppliers ||--o{ SupplierEntries : "دفتر الحساب"
    Branches ||--o{ SupplierEntries : ""
    Suppliers ||--o{ PurchaseInvoices : ""
    Suppliers ||--o{ SupplierPayments : ""
    Branches ||--o{ PurchaseInvoices : ""
    Branches ||--o{ PurchaseReturns : ""
    Branches ||--o{ SupplierPayments : ""
    PurchaseInvoices ||--|{ PurchaseInvoiceLines : ""
    ProductVariants ||--o{ PurchaseInvoiceLines : ""
    PurchaseInvoiceLines ||--o{ ProductUnits : "PurchaseLineId"
    PurchaseInvoices ||--o{ PurchaseReturns : ""
    PurchaseReturns ||--|{ PurchaseReturnLines : ""
    PurchaseInvoiceLines ||--o{ PurchaseReturnLines : ""
    PurchaseReturnLines ||--o{ PurchaseReturnUnits : ""
    ProductUnits ||--o{ PurchaseReturnUnits : ""
    PaymentMethods ||--o{ SupplierPayments : ""
    PaymentMethods ||--o{ PurchaseInvoices : "الدفع عند الشراء"
    PurchaseInvoices ||--o| SupplierPayments : "دفعة الشراء"
    PurchaseReturns ||--o| SupplierPayments : "استرداد نقدي"
    Shifts ||--o{ SupplierPayments : "اختياري"
```

**الفكرة المركزية:**
- **حساب المورد منفصل لكل فرع** عبر `SupplierBranchBalances` و`SupplierEntries` (إضافة فقط)، يُحدَّثان معاً في معاملة واحدة تحت قفل صف `(SupplierId, BranchId)`، فيساوي رصيد الفرع دائماً مجموع قيود دفتره (يفحصه اختبار).
- **الفرد البائع (جهاز مستعمل) مورد نوعه «فرد»**: له حساب ودفتر مثل أي مورد، وتُحفظ بيانات بطاقته مشفَّرة في `SupplierIdentities` معزولة عن استعلامات الموردين العادية.
- المشتريات تدخل المخزون عبر `IStockService` (حركة `PurchaseIn`) في **نفس المعاملة**، فتتحدث الكمية ومتوسط التكلفة.

**11 جدولاً** في هذه المجموعة.

---

## 4. الجداول

> كل جدول Auditable يحمل `CreatedAtUtc/ById` و`UpdatedAtUtc/ById`.
> **اتجاه الإشارة في حساب المورد:** الرصيد الموجب = **ما عليك للمورد**، والسالب = **لك عنده رصيد دائن** (مثل مرتجع أو دفعة مقدمة).

### 4.1 `Suppliers` — الموردون (عام للشركة)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Kind | tinyint | لا | 1=Company (مورد/شركة)، 2=Individual (فرد بائع) |
| Name | nvarchar(150) | لا | |
| Phone | nvarchar(20) | نعم | **إلزامي للفرد** |
| Address | nvarchar(300) | نعم | |
| Notes | nvarchar(500) | نعم | |
| IsActive | bit | لا | |
| Auditable + SoftDelete | | | |

**قيود:**
- فريد على `Name` للشركات (Filtered: `Kind = 1 AND IsDeleted = 0`).
- فريد على `Phone` للأفراد (Filtered: `Kind = 2 AND IsDeleted = 0`)، فيُعثر على الفرد المتكرر برقمه.
- لا يُحذف مورد له قيود في الدفتر بأي فرع (يُعطَّل فقط).

### 4.2 `SupplierIdentities` — توثيق بطاقة الفرد البائع (1:1 مع `Suppliers`)

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| SupplierId | int PK/FK | لا | للفرد فقط (`Kind = 2`) |
| NationalIdEncrypted | nvarchar(500) | لا | رقم البطاقة القومي مشفَّر بـ AES-256-GCM |
| NationalIdHash | nvarchar(64) | لا | SHA-256 (مملّح بمفتاح من الإعدادات) للفرادة والبحث دون فك التشفير |
| NationalIdLast4 | nvarchar(4) | لا | آخر 4 أرقام للعرض المقنَّع (`**********1234`) |
| FrontImageEncrypted | varbinary(max) | نعم | صورة وجه البطاقة مشفَّرة (PNG/JPEG حتى 2 MB) |
| FrontImageContentType | nvarchar(50) | نعم | `image/jpeg` أو `image/png` |
| BackImageEncrypted | varbinary(max) | نعم | صورة ظهر البطاقة مشفَّرة (PNG/JPEG حتى 2 MB) |
| BackImageContentType | nvarchar(50) | نعم | `image/jpeg` أو `image/png` |
| Auditable | | | |

**قيود:**
- فريد على `NationalIdHash` لمنع تكرار نفس الرقم القومي على فردين.
- لا يُحمَّل هذا الجدول في أي استعلام عادي للموردين.
- فك التشفير وعرض الرقم الكامل أو الصور يتطلب صلاحية **`Suppliers.ViewIdentity`** (للصاحب فقط)، وكل عملية عرض تُسجَّل في `ActivityLogs` بدون حفظ القيمة الحساسة.

### 4.3 `SupplierBranchBalances` — رصيد المورد في كل فرع — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| SupplierId | int FK | لا | PK مركّب |
| BranchId | int FK | لا | PK مركّب |
| Balance | decimal(18,2) | لا | الرصيد الحالي للفرع (الافتراضي 0)، يُحدَّث فقط في معاملات الدفتر |
| UpdatedAtUtc | datetime2 | لا | من `IClock` |
| RowVersion | rowversion | لا | |

- الصف يُنشأ عند أول قيد للمورد في الفرع.
- لا يظهر الرصيد إلا لمن يملك `SupplierAccounts.View`.

### 4.4 `PaymentMethods` — طرق الدفع

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | int PK | لا | |
| Name | nvarchar(60) | لا | فريد |
| Kind | tinyint | لا | 1=Cash، 2=Wallet، 3=Other |
| IsSystem | bit | لا | طريقة «نقدي» نظامية لا تُعطَّل ولا يتغير اسمها أو نوعها |
| IsActive | bit | لا | |
| DisplayOrder | int | لا | |
| Auditable | | | |

**Seed:** «نقدي» (نظامية) دائماً، و«فودافون كاش» و«إنستا باي» **فقط عندما يكون الجدول فارغاً**.

### 4.5 `PurchaseInvoices` — فواتير الشراء — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| Number | nvarchar(20) | لا | من `DocumentSequences` (`P-000001`)، فريد مع `BranchId` |
| BranchId | int FK | لا | فرع الاستلام |
| SupplierId | int FK | لا | مورد أو فرد |
| SupplierInvoiceNo | nvarchar(50) | نعم | رقم فاتورة المورد الورقية لمنع التكرار |
| InvoiceDateUtc | datetime2 | لا | تاريخ الفاتورة (الافتراضي الآن، ولا يكون في المستقبل) |
| Total | decimal(18,2) | لا | مجموع `LineTotal` للبنود |
| PaidAtCreation | decimal(18,2) | لا | المدفوع وقت التسجيل (0 = آجل، =`Total` = مدفوعة) |
| PaymentMethodId | int FK | نعم | إلزامي لو `PaidAtCreation > 0` |
| SupplierPaymentId | bigint FK | نعم | دفعة الشراء المنشأة |
| Status | tinyint | لا | 1=Posted، 2=Cancelled |
| CancelledAtUtc / CancelledById | | نعم | |
| CancelReason | nvarchar(300) | نعم | |
| Notes | nvarchar(500) | نعم | |
| Auditable | | | |

**قيود:**
- `CHECK (PaidAtCreation >= 0 AND PaidAtCreation <= Total)`.
- فريد على `(BranchId, SupplierId, SupplierInvoiceNo)` (Filtered: `SupplierInvoiceNo IS NOT NULL AND Status = 1`).
- فهارس: `(SupplierId, InvoiceDateUtc)`، و`(BranchId, InvoiceDateUtc)`.
- الفاتورة المعتمدة **لا تُعدَّل**: التصحيح بمرتجع أو إلغاء (القاعدة 13).

### 4.6 `PurchaseInvoiceLines` — بنود الفاتورة

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| PurchaseInvoiceId | bigint FK | لا | |
| VariantId | int FK | لا | |
| Location | tinyint | لا | 1=Goods (البضاعة)، 2=Storage (المخزون) |
| Quantity | int | لا | `CHECK (Quantity > 0)` |
| UnitCost | decimal(18,4) | لا | `CHECK (UnitCost > 0)` |
| LineTotal | decimal(18,2) | لا | `Money.Round2(Quantity × UnitCost)` |
| ReturnedQuantity | int | لا | المرتجع حتى الآن، `CHECK (ReturnedQuantity BETWEEN 0 AND Quantity)` |
| AppliedSalePrice | decimal(18,2) | نعم | سعر البيع الذي ضُبط وقت الشراء (لقطة) |
| AppliedMinSalePrice | decimal(18,2) | نعم | أقل سعر ضُبط وقت الشراء (لقطة) |
| Notes | nvarchar(300) | نعم | |
| RowVersion | rowversion | لا | |

- لمتغير مُتابَع بالرقم التسلسلي: عدد القطع المدخلة = `Quantity`، وتُنشأ صفوف `ProductUnits` بـ `PurchaseLineId` (يُضاف الـ Foreign Key في الـ Migration).
- لا يُمنع تكرار نفس المتغير في الفاتورة (لدفعتين بتكلفتين مختلفتين).

### 4.7 `PurchaseReturns` — مرتجعات الشراء — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| Number | nvarchar(20) | لا | `PR-000001` |
| BranchId | int FK | لا | |
| PurchaseInvoiceId | bigint FK | لا | الفاتورة الأصلية (إلزامية، ومن نفس الفرع) |
| SupplierId | int FK | لا | من الفاتورة |
| ReturnDateUtc | datetime2 | لا | |
| Total | decimal(18,2) | لا | قيمة الرصيد الدائن للمورد |
| Reason | nvarchar(300) | لا | إلزامي |
| RefundPaymentId | bigint FK | نعم | استرداد نقدي من المورد (إن حدث) |
| Auditable | | | |

### 4.8 `PurchaseReturnLines` — بنود المرتجع

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| PurchaseReturnId | bigint FK | لا | |
| PurchaseInvoiceLineId | bigint FK | لا | |
| VariantId | int FK | لا | |
| Location | tinyint | لا | من أين تُسحب الكمية الآن (الافتراضي مكان البند الأصلي) |
| Quantity | int | لا | `CHECK (Quantity > 0)`، ولا تتجاوز المتبقي القابل للإرجاع |
| UnitCost | decimal(18,4) | لا | تكلفة البند الأصلي |
| LineTotal | decimal(18,2) | لا | |

### 4.9 `PurchaseReturnUnits` — القطع التسلسلية المرتجعة

| العمود | النوع | ملاحظات |
|---|---|---|
| PurchaseReturnLineId | bigint FK | PK مركّب |
| ProductUnitId | bigint FK | PK مركّب |

### 4.10 `SupplierPayments` — دفعات الموردين — `IBranchOwned`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| Number | nvarchar(20) | لا | `SP-000001` (نوع ترقيم جديد `SupplierPayment`) |
| BranchId | int FK | لا | |
| SupplierId | int FK | لا | |
| Direction | tinyint | لا | 1=ToSupplier (دفعت)، 2=FromSupplier (استرداد من المورد) |
| PaymentMethodId | int FK | لا | |
| Amount | decimal(18,2) | لا | `CHECK (Amount > 0)` |
| PaidAtUtc | datetime2 | لا | |
| ShiftId | bigint FK | نعم | الوردية (للنقدي من الدرج، وتستخدمه المجموعة 5) |
| PurchaseInvoiceId | bigint FK | نعم | لدفعة الشراء وقت التسجيل |
| PurchaseReturnId | bigint FK | نعم | لاسترداد نقدي عن مرتجع |
| Reference | nvarchar(100) | نعم | مرجع التحويل (المحفظة) |
| Notes | nvarchar(300) | نعم | |
| Status | tinyint | لا | 1=Posted، 2=Voided |
| VoidedAtUtc / VoidedById / VoidReason | | نعم | |
| Auditable | | | |

الدفعات العامة على الحساب **لا تُوزَّع على فواتير بعينها** (القرار 3)، وتخفض رصيد المورد في الفرع فقط.

### 4.11 `SupplierEntries` — دفتر حساب المورد (إضافة فقط) — `IBranchOwned`، `IAppendOnly`

| العمود | النوع | Null | ملاحظات |
|---|---|---|---|
| Id | bigint PK | لا | |
| SupplierId | int FK | لا | |
| BranchId | int FK | لا | إجباري (حساب منفصل لكل فرع) |
| Type | tinyint | لا | انظر الجدول بالأسفل |
| Amount | decimal(18,2) | لا | موجب يزيد ما عليك، وسالب ينقصه، ولا يساوي صفراً |
| BalanceAfter | decimal(18,2) | لا | رصيد الفرع بعد القيد |
| SourceType | tinyint | نعم | نوع المستند (`DocumentType`) |
| SourceId | bigint | نعم | رقم المستند |
| ReversalOfEntryId | bigint FK | نعم | القيد المعكوس (للإلغاء والإبطال) |
| Reason | nvarchar(300) | نعم | **إلزامي** للتسويات اليدوية والإلغاء والإبطال |
| CreatedAtUtc | datetime2 | لا | من `IClock` |
| CreatedById | int FK | نعم | |

| قيمة `Type` | المعنى | الإشارة |
|---|---|---|
| 1 OpeningBalance | رصيد افتتاحي (استيراد أو بداية) | + (أو − لرصيد دائن) |
| 2 PurchaseInvoice | فاتورة شراء | + |
| 3 PurchaseReturn | مرتجع شراء | − |
| 4 Payment | دفعة للمورد | − |
| 5 Refund | استرداد من المورد | + |
| 6 Adjustment | تسوية يدوية (صاحب فقط) | ± |
| 7 InvoiceCancellation | إلغاء فاتورة | − |
| 8 PaymentVoid | إبطال دفعة | + |

**فهارس:** `(BranchId, SupplierId, Id)`، و`(SourceType, SourceId)`.
**الاتساق:** `SupplierBranchBalances.Balance = Σ Amount` لكل `(SupplierId, BranchId)`، ويُختبر.

---

## 5. قواعد العمل

**الموردون والأفراد وتوثيق البطاقة**
1. المورد يُضاف من شاشة الشراء نفسها أو من شاشة الموردين، والشركة باسم فريد، والفرد برقم هاتف فريد (يُعاد استخدامه عند التكرار).
2. **بطاقة الفرد إلزامية للأمان:** عند إنشاء فرد بائع أو الشراء من فرد، يجب وجود رقم البطاقة القومي (14 رقماً مصرياً) في `SupplierIdentities` مع إمكانية رفع صورتي الوجه والظهر (PNG/JPEG حتى 2 MB لكل صورة). تُشفَّر البيانات قبل الحفظ، ولا تُعرض أو تُحمَّل الصور إلا بصلاحية `Suppliers.ViewIdentity` (الصاحب فقط) مع تسجيل حدث في `ActivityLogs`.
3. لا يُستخدم مورد معطَّل في فاتورة جديدة، ولا يُحذف مورد له قيود في أي فرع.
4. **حساب المورد منفصل لكل فرع:** موظف الفرع يرى رصيد ودفتر فرعه فقط (بصلاحية `SupplierAccounts.View`)، والصاحب يرى كل فرع وإجمالي الشركة.

**فاتورة الشراء**
5. الفاتورة تتطلب بنداً واحداً على الأقل، وكميات موجبة، **وتكلفة وحدة أكبر من صفر**. والإجمالي = مجموع `LineTotal` (تقريب كل سطر بـ `Money`). ولا خصم أو مصاريف على مستوى إجمالي الفاتورة في النسخة الأولى.
6. وجهة كل بند: البضاعة أو المخزون. وسعر البيع وأقل سعر (اختياريان) يُضبطان على المتغير ويتطلبان `Products.ChangePrice`، وبشرط `MinSalePrice <= SalePrice`، ويُحفظان في لقطة البند. ويرجع الرد **تحذيراً** (`sale_price_below_cost`) إن كان سعر البيع أقل من التكلفة الجديدة، دون منع.
7. عند الشراء بمنتج موجود بكود جديد (مورد آخر): يُرسل البند `newCode` اختيارياً، فيُضاف كـ `ProductCodes` للمتغير نفسه (يُراعى فرادة الكود عالمياً).
8. **الدفع وقت التسجيل:** `PaidAtCreation` من 0 إلى الإجمالي، وطريقة الدفع إلزامية لو أكبر من صفر. فيُنشأ قيد `PurchaseInvoice (+Total)` ثم دفعة وقيد `Payment (−Paid)`. والمتبقي يظل في حساب المورد بالفرع (آجل).
9. **كل ما يلي في معاملة واحدة بترتيب أقفال ثابت** (ADR-0007): أقفال المخزون (مرتبة)، ثم تكلفة الفرع والشركة، ثم قفل صف `(SupplierId, BranchId)` في `SupplierBranchBalances`، ثم **رقم المستند أخيراً**. وفشل أي خطوة يلغي كل شيء.
10. كل بند يستدعي `IStockService` (`PurchaseIn`) فيزيد الرصيد في البضاعة أو المخزون ويحدّث المتوسط ويرفض المتغير المجمَّد بجرد (`stock_frozen_by_count`).
11. **الأجهزة (IMEI/Serial):** لكل قطعة صف في `ProductUnits` بتكلفتها الفعلية وحالتها (جديد/مستعمل) وملاحظاتها، والـ IMEI المكرر يرفض الفاتورة كلها.
12. الفاتورة تحمل `[Idempotent]`، فإعادة المحاولة بنفس المفتاح لا تُنشئ فاتورة ثانية ولا حركة مخزن ثانية.
13. **لا تعديل لفاتورة معتمدة.** التصحيح:
    - **إلغاء** (`Purchases.Cancel`، وسبب إلزامي): مسموح فقط إن كانت كل الكميات ما زالت موجودة بالكامل (لم تُبَع ولم يُرجَع منها ولم تُنقل ولم تُعدّ في جرد معتمد)، وبلا قطع تسلسلية مباعة. يعكس حركات المخزون، ويُنشئ قيد `InvoiceCancellation` (وإبطال دفعة الشراء إن وُجدت)، ويُسجَّل في `ActivityLogs`.
    - أو **مرتجع شراء** للجزء المعيب أو الزائد.

**الدفعات**
14. دفعة المورد (`ToSupplier`) تخفض رصيده في الفرع بمبلغ موجب بطريقة دفع. **يُسمح بدفعة تتجاوز الرصيد** (تصير دفعة مقدمة برصيد سالب) مع تحذير `payment_exceeds_balance`.
15. الدفعة النقدية يمكن ربطها بوردية (`ShiftId`) لتدخل في جرد الدرج بالمجموعة 5. وللكاشير غير الصاحب تتطلب وردية مفتوحة (تُربط تلقائياً)، وللصاحب اختيارية.
16. **إبطال الدفعة** (`SupplierPayments.Void`) بسبب إلزامي: يعكس القيد بقيد `PaymentVoid`، ولا تُبطَل دفعة الشراء المرتبطة بفاتورة (تُلغى الفاتورة بدلاً منها).
17. تسوية يدوية للحساب (`Adjustment`) للصاحب فقط (`SupplierAccounts.Adjust`) بسبب إلزامي وتُسجَّل في السجل.

**مرتجع الشراء**
18. المرتجع مرتبط بفاتورة معتمدة من نفس الفرع، وكمية كل بند ≤ `Quantity − ReturnedQuantity`، ويُقفل صف البند أثناء المرتجع لمنع تجاوز الكمية مع تزامن طلبين.
19. يُسحب من المكان المحدد (الافتراضي مكان البند الأصلي) ويجب أن تتوفر الكمية فيه الآن، ولا مرتجع على منتج مجمَّد بجرد. والقطع التسلسلية المرتجعة يجب أن تكون `InStock` وتصير `ReturnedToSupplier`.
20. **قيمة المرتجع بتكلفة البند الأصلي** (`UnitCost` من الفاتورة)، وتُنشئ قيد `PurchaseReturn (−)`، فينقص ما عليك للمورد بالفرع (أو يصير رصيداً دائناً). ويُعاد حساب متوسط التكلفة بخروج الكمية بتلك التكلفة.
21. استرداد نقدي من المورد (إن وجد) = دفعة `FromSupplier` مرتبطة بالمرتجع، وتزيد الرصيد.

**الحساب والتقارير والتصدير**
22. كشف حساب المورد (لفرع محدد): القيود بالترتيب مع الرصيد التراكمي، ورصيد أول الفترة وآخرها، وتصفية بالفترة (`period` أو `fromUtc/toUtc`).
23. ملخص المورد: إجمالي المشتريات، والمرتجعات، والمدفوع، والمسترد، والرصيد، **وقيمة ما اشتُري للمخزون (غير القابل للبيع)** (SHP-08)، وآخر فاتورة.
24. **تصدير كشف الحساب والأرصدة:** الخادم يصدّر **Excel** (`ClosedXML`) و**PDF** (بمكتبة تدعم العربية RTL وبرخصة تجارية مجانية مناسبة) عبر معامل `format=excel|pdf`، مع إتاحة بيانات الـ JSON للديسكتوب لطباعتها محلياً عند الحاجة.

**الاستيراد من Excel**
25. استيراد الموردين وأرصدتهم الافتتاحية (نوع جديد `SuppliersAndOpeningBalances`): معاينة إلزامية ثم اعتماد في معاملة، وأعمدة (الاسم، النوع، الهاتف، العنوان، ملاحظات، الرصيد الافتتاحي، الرقم القومي للفرد). الرصيد يدخل قيد `OpeningBalance` في فرع الاستيراد. بصلاحية `Imports.Run` (الصاحب فقط).

---

## 6. التعديلات على كود المجموعتين 1 و2

### أ) تعديلات تمهيدية (المرحلة 0)

| # | الملف | التعديل | السبب |
|---|---|---|---|
| 0.1 | `docs/PROJECT-STATE.md` | تنظيف البند المفتوح عن `AuditInterceptor` وتحديث التاريخ | الوثيقة تذكره مفتوحاً مع أنه صُحِّح في المجموعة 2 |
| 0.2 | `docs/adr/0007-lock-order-and-numbering.md` | ترتيب الأقفال العام (المخزون ← التكلفة ← رصيد المورد بالفرع ← الترقيم أخيراً) | عمليات الشراء والمرتجع تقفل مورداً ومخزوناً معاً |
| 0.3 | `docs/erd/ERD-02-Products-Inventory.md` | تأكيد مطابقته للإصدار 5 | التصميم يطابق الكود قبل البناء عليه |

### ب) تعديلات ضمن خطوات المجموعة

| الملف | التعديل |
|---|---|
| `Domain/Numbering/DocumentType.cs` | إضافة `SupplierPayment = 10` |
| `Application/Numbering/DefaultDocumentSequences.cs` | بادئة `SupplierPayment = SP` |
| `Infrastructure/Persistence/Seeding/DatabaseSeeder.cs` | تسلسل `SP` لكل الفروع، وطرق الدفع («نقدي» دائماً، والمحافظ عند الفراغ) |
| `Application/Authorization/PermissionCatalog.cs` | مطابقة الصلاحيات أدناه، وإضافة الناقص فقط (ومنها `Suppliers.ViewIdentity`) |
| `Domain/Imports/ImportBatch.cs` و`ImportKind` | إضافة نوع `SuppliersAndOpeningBalances` |
| `Application/Imports/*` و`Infrastructure/Imports/*` و`ImportsController.cs` | مسار معاينة واعتماد الموردين وقالبهم |
| `Infrastructure/Security/` | خدمة تشفير البيانات الحساسة (`IPiiProtector` بـ AES-256-GCM + مفتاح من الإعدادات `Security:PiiEncryptionKey`) |
| `Infrastructure/Persistence/AppDbContext.cs` و`IAppDbContext.cs` | `DbSet`s والفلاتر (`IBranchOwned` على `SupplierBranchBalance` و`SupplierEntry`، و`IAppendOnly` على `SupplierEntry`) |
| الـ Migration | `AddSuppliersAndPurchasing`: الجداول الـ 11، وFK على `ProductUnits.PurchaseLineId` |
| `Application/Activity/ActivityActions.cs` و`ActivityEntityTypes.cs` | إجراءات وأنواع الكيانات (بما فيها `SupplierIdentity.Viewed`) |
| `Application/Common/ErrorCodes.cs` و`ValidationMessages.cs` | أكواد الأخطاء ورسائلها بالعربية |
| `docs/deploy/ENV.md` | توثيق `Security__PiiEncryptionKey` |
| `tests/.../PermissionCatalogTests.cs` | تحديث العدد وقائمة صلاحيات الصاحب (`SupplierAccounts.Adjust` و`Suppliers.ViewIdentity`) |

### ج) الصلاحيات المطلوبة (نطاق Desktop)

| الكود | المعنى | Owner فقط؟ |
|---|---|---|
| `Suppliers.View/Create/Update/Delete` | الموردون (الحذف = تعطيل) | لا |
| `Suppliers.ViewIdentity` | عرض الرقم القومي وصور بطاقة الفرد البائع | **نعم** |
| `SupplierAccounts.View` | رؤية الأرصدة والكشوف والملخصات | لا |
| `SupplierAccounts.Adjust` | تسوية يدوية للحساب | **نعم** |
| `SupplierPayments.View/Create/Void` | دفعات الموردين وإبطالها | لا |
| `Purchases.View/Create/Cancel` | فواتير الشراء وإلغاؤها | لا |
| `PurchaseReturns.View/Create` | مرتجعات الشراء | لا |
| `PaymentMethods.View/Manage` | طرق الدفع | لا |
| `Products.ChangePrice` | ضبط السعر وقت الشراء (موجودة) | لا |
| `Imports.Run` | استيراد الموردين (موجودة) | نعم |
| `Reports.Suppliers` | تصدير حسابات الموردين (Excel وPDF) | لا |

---

## 7. القرارات المعتمدة

| # | القرار | المعتمد |
|---|---|---|
| 1 | الشراء من الأفراد | **الفرد مورد نوعه `Individual`** بحساب ودفتر ورقم هاتف إلزامي |
| 2 | نطاق حساب المورد | **حساب منفصل لكل فرع** (`SupplierBranchBalances` و`SupplierEntries` معزولان بالفرع) |
| 3 | توزيع الدفعات على الفواتير | **لا توزيع**: الدفعة تخفض رصيد الفرع فقط |
| 4 | دفعة تتجاوز الرصيد | **مسموحة** مع تحذير (`payment_exceeds_balance`) |
| 5 | تعديل الفاتورة المعتمدة | **لا تعديل**: إلغاء بشروط، أو مرتجع |
| 6 | خصم أو مصاريف على إجمالي فاتورة المورد | **خارج النسخة الأولى** (التكلفة لكل بند، وشحن العميل يخص المبيعات) |
| 7 | ملف PDF لكشف الحساب | **الاثنان معاً**: تصدير Excel وPDF من الخادم، مع إتاحة البيانات للديسكتوب |
| 8 | تكلفة المرتجع في المتوسط | **تخرج بتكلفة البند الأصلي** وتُعاد حساب المتوسط |
| 9 | ضبط السعر وقت الشراء | يتطلب `Products.ChangePrice` ويحذّر إن كان أقل من التكلفة |
| 10 | طرق الدفع | **جدول `PaymentMethods` يُعرَّف هنا** («نقدي» نظامية + محافظ يضيفها الصاحب) |
| 11 | تسوية الحساب اليدوية | **للصاحب فقط** (`SupplierAccounts.Adjust`) بسبب إلزامي |
| 12 | توثيق بطاقة الفرد البائع | **إلزامي للأمان**: رقم قومي + صور البطاقة مشفَّرة في `SupplierIdentities` بصلاحية `Suppliers.ViewIdentity` (للصاحب فقط) وتسجيل في `ActivityLogs` |

---

## 8. خطة التنفيذ

نفس أسلوب المجموعتين السابقتين: **Pull Request لكل مرحلة**، وكل خطوة بناء نظيف (Warnings أخطاء) واختبارات خضراء ثم commit مستقل.

### المرحلة 0 — تجهيز

| # | الخطوة | الـ commit |
|---|---|---|
| 0.1 | تنظيف `PROJECT-STATE.md` (البند المفتوح، التاريخ) وتحديث `ERD-03` بالإصدار 2 | `docs: refresh project state and approve erd 03` |
| 0.2 | `ADR-0007` ترتيب الأقفال والترقيم | `docs: adr lock order` |

### المرحلة A — الكيانات والقواعد الصرفة

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| A1 | الكيانات والـ Enums | `Domain/Suppliers/` (Supplier, SupplierIdentity, SupplierBranchBalance, SupplierEntry, `SupplierEnums.cs`)، `Domain/Purchasing/` (PurchaseInvoice, PurchaseInvoiceLine, PurchaseReturn, PurchaseReturnLine, PurchaseReturnUnit, SupplierPayment, `PurchasingEnums.cs`)، `Domain/Payments/PaymentMethod.cs` | `feat(domain): suppliers and purchasing entities` |
| A2 | القواعد الصرفة | حساب إجمالي الفاتورة وتقريب البنود، والكمية القابلة للإرجاع، وحساب الرصيد من القيود، والتحقق من الرقم القومي المصري (14 رقماً) | `feat(domain): purchasing rules` |

### المرحلة B — القاعدة والتشفير والأقفال

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| B1 | الإعدادات | `SuppliersConfigurations.cs` و`PurchasingConfigurations.cs`، و`DbSet`s والفلاتر، و`IAppendOnly` على الدفتر | `feat(infra): suppliers and purchasing mapping` |
| B2 | الـ Migration | `AddSuppliersAndPurchasing` وFK على `ProductUnits.PurchaseLineId` | `feat(infra): suppliers and purchasing migration` |
| B3 | الترقيم والـ Seed | `DocumentType.SupplierPayment` والبادئة وتسلسلات كل الفروع وطرق الدفع | `feat: supplier payment sequence and payment methods seed` |
| B4 | الصلاحيات | مطابقة الكتالوج وتحديث اختباره (`SupplierAccounts.Adjust` و`Suppliers.ViewIdentity`) | `feat(app): suppliers and purchasing permissions` |
| B5 | الأقفال والتشفير | `ISupplierBalanceLock` (قفل `(SupplierId, BranchId)`) و`IPiiProtector` (AES-256-GCM مع فحص المفتاح عند الإقلاع) | `feat(infra): supplier balance lock and pii protector` |

### المرحلة C — الموردون وطرق الدفع وبطاقة الفرد

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| C1 | طرق الدفع | CRUD وحماية «نقدي»، `PaymentMethodsController` | `feat: payment methods` |
| C2 | الموردون والبطاقة | إضافة وتعديل وتعطيل، قواعد الفرد والشركة، وحفظ/عرض بطاقة الفرد المشفَّرة (`Suppliers.ViewIdentity` + `ActivityLogs`) | `feat: suppliers and encrypted identities` |

### المرحلة D — فواتير الشراء

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| D1 | خدمة `PurchaseService` | التحقق، إنشاء الفاتورة، `IStockService`، القطع التسلسلية، ضبط الأسعار، الأكواد الجديدة، قيود الدفتر بالفرع، الدفع وقت التسجيل، والرقم آخراً | `feat: purchase invoices` |
| D2 | الـ Endpoints | `POST purchases` (`[Idempotent]`)، `GET purchases`، `GET purchases/{id}`، `GET purchases/{id}/label-items` | `feat: purchase endpoints` |
| D3 | الإلغاء | شروط الإلغاء وعكس الحركات والقيود وإبطال الدفعة، `POST purchases/{id}/cancel` | `feat: purchase cancellation` |
| D4 | التزامن | شراء متزامن لنفس المتغير من فرعين، وتكرار الـ Idempotency، وIMEI مكرر | `test: purchase concurrency` |

### المرحلة E — الدفعات وحساب المورد والتصدير (Excel وPDF)

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| E1 | الدفعات | `SupplierPaymentService` والقيود والتحذيرات والربط بالوردية، والإبطال | `feat: supplier payments` |
| E2 | الدفتر والكشف | كشف الحساب لكل فرع برصيد تراكمي وفترة، والملخص والإجمالي، والتسوية اليدوية | `feat: supplier statement` |
| E3 | التصدير | تصدير كشف الحساب وقائمة الأرصدة بصيغتي **Excel** (ClosedXML) و**PDF** (عربي RTL) | `feat: supplier excel and pdf exports` |
| E4 | التزامن | 20 دفعة متوازية على نفس المورد بالفرع = لا فقد في الرصيد، واتساق الرصيد مع الدفتر | `test: supplier account concurrency` |

### المرحلة F — مرتجع الشراء

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| F1 | الخدمة | الكمية القابلة للإرجاع، قفل البند، السحب من المكان، القطع التسلسلية، قيد المرتجع، وتحديث المتوسط | `feat: purchase returns` |
| F2 | الـ Endpoints | `POST purchase-returns` (`[Idempotent]`)، `GET purchase-returns`، `GET purchases/{id}/returnable`، والاسترداد النقدي | `feat: purchase return endpoints` |
| F3 | التزامن | مرتجعان متوازيان على نفس البند لا يتجاوزان الكمية | `test: purchase return concurrency` |

### المرحلة G — استيراد الموردين

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| G1 | الاستيراد | قالب الموردين والمعاينة والاعتماد بقيود الرصيد الافتتاحي في فرع الاستيراد | `feat: supplier import` |

### المرحلة H — الإغلاق

| # | الخطوة | المحتوى | الـ commit |
|---|---|---|---|
| H1 | البوابات | `Group3GateTests` (كل Endpoint محمي، و`[Idempotent]`، وصلاحيات الصاحب، وعزل الفروع، واتساق الرصيد مع الدفتر) | `test: group 3 gates` |
| H2 | التوثيق | تحديث `PROJECT-STATE.md` و`ERD-03` و`ENV.md` | `docs: group 3 complete` |

### مسارات الـ Endpoints

| المجال | المسارات |
|---|---|
| طرق الدفع | `GET/POST /api/v1/payment-methods`، `PUT /api/v1/payment-methods/{id}` |
| الموردون | `GET/POST /api/v1/suppliers`، `GET/PUT /api/v1/suppliers/{id}`، `POST /api/v1/suppliers/{id}/activate` و`…/deactivate` |
| بطاقة الفرد | `GET/PUT /api/v1/suppliers/{id}/identity`، `GET/PUT /api/v1/suppliers/{id}/identity/front`، `GET/PUT /api/v1/suppliers/{id}/identity/back` |
| حساب المورد | `GET /api/v1/suppliers/{id}/statement`، `GET /api/v1/suppliers/{id}/summary`، `GET /api/v1/suppliers/summary`، `GET /api/v1/suppliers/{id}/statement/export?format=excel\|pdf`، `POST /api/v1/suppliers/{id}/adjustments` |
| فواتير الشراء | `POST /api/v1/purchases`، `GET /api/v1/purchases`، `GET /api/v1/purchases/{id}`، `POST /api/v1/purchases/{id}/cancel`، `GET /api/v1/purchases/{id}/label-items`، `GET /api/v1/purchases/{id}/returnable` |
| الدفعات | `POST /api/v1/supplier-payments`، `GET /api/v1/supplier-payments`، `GET /api/v1/supplier-payments/{id}`، `POST /api/v1/supplier-payments/{id}/void` |
| المرتجعات | `POST /api/v1/purchase-returns`، `GET /api/v1/purchase-returns`، `GET /api/v1/purchase-returns/{id}` |
| الاستيراد | `GET /api/v1/imports/template?kind=suppliers`، `POST /api/v1/imports/suppliers/preview`، `POST /api/v1/imports/{id}/apply` |

---

## 9. اختبارات القبول

| الاختبار | المتوقع |
|---|---|
| فاتورة شراء مدفوعة بالكامل | قيدان (فاتورة ودفعة) ورصيد الفرع = قبل، والمخزون زاد، والمتوسط تغيّر |
| فاتورة آجلة / دفع جزئي | رصيد الفرع يزيد بالإجمالي أو بالمتبقي فقط |
| عزل فروع المورد | مشتريات ودفعات فرع 2 لا تغيّر رصيد فرع 1، وموظف فرع 2 لا يرى كشف فرع 1 |
| فرد بائع بدون رقم قومي أو برقم قومي غير صالح | 400 |
| حفظ بطاقة فرد ثم قراءتها من القاعدة مباشرة | القيمة في القاعدة مشفَّرة ولا تحتوي الرقم القومي نصاً صريحاً |
| عرض بطاقة فرد بغير الصاحب / بالصاحب | 403 لغير الصاحب، 200 للصاحب مع سجل في `ActivityLogs` |
| تكلفة وحدة صفرية / مورد معطَّل / IMEI مكرر | 400 / مرفوض / 409 وتراجع كامل |
| متغير مجمَّد بجرد | `stock_frozen_by_count` |
| إعادة نفس الطلب بنفس `Idempotency-Key` / بجسم مختلف | فاتورة واحدة / 422 |
| شراء بسعر بيع أقل من التكلفة / بدون `Products.ChangePrice` | ينجح مع تحذير `sale_price_below_cost` / 403 |
| الباركود الجديد على منتج موجود | يُضاف كود، والبحث يصل لنفس المتغير |
| بند وجهته المخزون | يزيد `StorageLevels` ولا يظهر في البيع |
| 20 دفعة متوازية لنفس المورد بالفرع | الرصيد = البداية − المجموع، بلا فقد، و`Balance = Σ Amount` |
| دفعة تتجاوز الرصيد | تنجح مع تحذير، والرصيد سالب |
| إبطال دفعة / إبطال دفعة مرتبطة بفاتورة | قيد عكسي / مرفوض |
| إلغاء فاتورة سليمة / بيع منها جزء | تُعكس الحركات والقيود / مرفوض |
| مرتجعان متوازيان على نفس البند | أحدهما يفشل ولا يتجاوز مجموعهما الكمية |
| مرتجع شراء واسترداد نقدي | الرصيد ينقص بالتكلفة الأصلية ويعاد حساب المتوسط، والاسترداد يعيد الرصيد |
| تصدير كشف الحساب Excel وPDF | ملف صالح لكل صيغة بنوع المحتوى الصحيح |
| استيراد موردين برصيد افتتاحي | قيد `OpeningBalance` في فرع الاستيراد |
| كل Endpoint جديد | محمي بصلاحية موجودة في الكتالوج (اختبار آلي) |

---

## 10. ما تعتمد عليه المجموعات القادمة من هذه المجموعة

| الجدول / الخدمة | يستخدمه |
|---|---|
| `SupplierPayments` (الاتجاه، الطريقة، الوردية) | الخزنة وجرد الدرج والمحافظ (5) |
| `SupplierBranchBalances` و`SupplierEntries` | تقارير «المستحق للموردين» بالفرع وللشركة (5) |
| `PurchaseInvoiceLines.UnitCost` والمخزون | تكلفة البضاعة وتقارير الأرباح (5) |
| `PaymentMethods` | المبيعات والمصاريف وطرق الدفع في الموقع (4 و5 و9) |
| `PurchaseInvoices` بقيمتها | الحركة اليومية والتقارير بالفترة (5) |
| `ISupplierBalanceLock` وترتيب الأقفال | أي عملية تلمس المخزون وحساب المورد معاً |
| `ProductUnits.PurchaseLineId` (FK) | تتبّع الجهاز إلى فاتورة شرائه (4) |
