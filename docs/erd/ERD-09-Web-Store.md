# ERD-09 | بيانات المتجر الإلكتروني ودورة الطلب

**Elmahata Store · تصميم مقترح للباك إند · ٢٠ ديسمبر ٢٠٢٦ · SQL Server وEF Core**

[خطة المجموعة ٩](../plans/PLAN-09-Web-Store.md) · [عقد المجموعة ٦](../plans/GROUP-06-WEB-ORDER-BENEFITS.md) · [تسليم المجموعة ٧](../plans/GROUP-07-WEB-SHIPPING-HANDOFF.md) · [ADR-0007](../adr/0007-lock-order-and-numbering.md)

يمثّل `WebOrders` طلبًا يراه العميل برقم ثابت. قد يمر الطلب بأكثر من محاولة سعر وحجز. تتبع كل محاولة وثيقة سعر واحدة، ولا تنفذ إلا محاولة واحدة. تُحفظ الدفعات على الطلب نفسه حتى عند تغيير المحاولة. الجداول الجديدة أدناه مقترحة للمراجعة مقابل خرائط EF في المرحلة ٠.

## ١. قواعد مشتركة وحدود المسؤولية

| المصدر القائم | ما يبقى فيه |
|---|---|
| `Users` و`PermissionCatalog` | المالك وموظفو المحل والموقع. نوع موظف الموقع `UserType.WebStaff` ونطاق الصلاحيات Web. |
| `Customers` و`CustomerAccounts` و`CustomerPasswordResets` و`RefreshTokens` | سجل العميل العام وهاتفه المطبع الفريد، وحساب اختياري واحد لكل عميل. البريد فريد وGoogleSubject قائم. لا جدول مستخدمين جديد للعملاء. |
| `Products` و`ProductVariants` و`StockLevels` و`ProductUnits` | الهوية والكميات والحجز والسيريالات والتكلفة وأسعار القنوات. طبقة النشر تتحكم في الظهور فقط. |
| `PriceDocuments` و`PriceLines` و`DiscountAllocations` و`WebBenefitReservations` و`WebPriceReturns` | العقد المالي للبنود وحقوق العروض والقسائم وحالة الحجز وتصحيح المزايا. لا نسخ لقواعد الخصم أو إعادة حساب بتاريخ جديد. |
| `ShippingOrders` و`ShippingEvents` و`ShipmentReturns` و`CarrierEntries` | مصدر حالة الشحنة والتسليم والرفض والفحص وذمة الشركة. يحتفظ دفتر المالية بقبض الشركة الفعلي. |

**اصطلاحات الجداول الجديدة.** المفتاح Id من نوع bigint ما لم يذكر غير ذلك. تطابق مفاتيح الكيانات القائمة أنواعها الفعلية. BranchId وCustomerId وAccountId وUserId وProductId وVariantId من نوع int. المبالغ بالجنيه decimal(18,2)، والتكلفة بدقة مخزون ومبيعات المشروع قبل التقريب النهائي. الكمية عدد صحيح موجب. الأوقات datetime2 بقيم UTC من الخادم. المعرّفات العشوائية uniqueidentifier غير فارغة. علامة ? تعني قبول الفراغ. حقول النصوص العربية nvarchar محدودة الطول. طبّق منع الحذف المتسلسل على السجلات التاريخية.

كل جدول تشغيلي تابع لفرع يحمل BranchId ويطبق IBranchOwned مع فلاتر القراءة وحماية الكتابة ومفتاح بديل (BranchId, Id). تضاف مفاتيح مركبة بين الأب والابن تتضمن الفرع والطلب كلما أمكن. جدول العميل العام يبقى على مستوى الحساب. تثبت ملكية الطفل عبر الأب حتى عند جلبه بمعرّفه مباشرة. تستخدم الجداول القابلة للتغيير RowVersion، ويحفظ كل تغيير تشغيلي وقت التنفيذ وهويته وسببه عند التصحيح.

## ٢. الهوية ونشر المنتجات والسلة

```mermaid
erDiagram
    Customers ||--o| CustomerAccounts : login
    CustomerAccounts ||--o{ WebAddresses : saves
    CustomerAccounts |o--o{ WebCarts : owns
    WebGuestSessions |o--o{ WebCarts : owns
    WebCarts ||--o{ WebCartItems : contains
    WebListings ||--|{ WebListingVariants : publishes
    WebListingVariants ||--o{ WebCartItems : selected
    ProductVariants ||--o{ WebListingVariants : source
```

| جدول مقترح | الحقول الأساسية والقيود |
|---|---|
| WebStoreSettings | مفتاح الفرع، Enabled، HoldMinutes افتراضيًا 1440 وموجب، WhatsAppNumber، ContactMailbox، RowVersion. تحدد تهيئة الخادم الفرع الفعّال. لا توضع مفاتيح المزود هنا. |
| WebDeliveryRoutes | BranchId، GovernorateId، CompanyId، IsActive. شركة افتراضية فعالة واحدة لكل فرع ومحافظة بفهرس فريد مرشّح. مبلغ التعريفة من ShippingRates. |
| WebAddresses | AccountId، Label، RecipientName، Phone، WhatsApp، GovernorateId، City، Address، PostalCode?، IsDefault، DisabledAtUtc?. عنوان افتراضي نشط واحد لكل حساب. لا تحدث العناوين المحفوظة طلبًا سابقًا. |
| WebGuestSessions | BranchId، SessionHash فريد، ExpiresAtUtc، RevokedAtUtc?. جلسة لسلة الزائر وإرسال طلبه. لا تدخل في هوية الموظف. |
| WebCategories | BranchId، ParentId? في نفس الفرع، Name، Slug، SortOrder، IsActive. مسار فريد في الفرع ومنع الدورات. |
| WebListings | BranchId، ProductId، CategoryId، Slug، Title، Description، FeaturedRank?، PublishedAtUtc?، HiddenAtUtc?. فريد بالمنتج داخل الفرع وفريد بالمسار. يحتفظ بسجل الإخفاء والنشر. |
| WebListingVariants | ListingId، VariantId، IsVisible، SortOrder. فريد داخل الإعلان. تحقق من انتماء المتغير إلى نفس المنتج ومن وصول بضاعة مؤهلة. لا حقل سعر يدوي إضافي. |
| WebMedia | BranchId، Purpose، ObjectKey فريد، ContentType، SizeBytes، State، UploadedAtUtc، OwnerSessionId? أو OwnerAccountId? للرفع الخاص. لا تخزن رابطًا عامًا للإثبات. تستخدم مفاتيح تخزين منفصلة عن صور الكتالوج. |
| WebProductImages | ListingId، ListingVariantId?، MediaId، AltText، SortOrder، IsCover. تحقق من ملكية المتغير والغرض. صورة غلاف واحدة لكل نطاق وصورة صالحة على الأقل عند النشر. |
| WebFavorites | AccountId، ListingId، CreatedAtUtc. فريد للحساب والإعلان. يعاد تطبيق فلتر النشر عند العرض. |
| WebCarts | BranchId، AccountId?، GuestSessionId?، Status، UpdatedAtUtc، RowVersion. مالك واحد حصريًا. فهرسان مرشّحان لسلة نشطة واحدة لكل مالك وفرع. |
| WebCartItems | CartId، ListingVariantId، Quantity، IsExtra. فريد على (CartId, ListingVariantId, IsExtra). سطر إضافي واحد فقط بكمية ١ وفق WebCartRequest. |

**ضوابط الدخول والربط**

- أنشئ جلسة عميل بهوية متميزة عن الموظف. لا يستطيع تسجيل البريد أو Google تعيين دور أو فرع أو UserId. اربط Google بعد التحقق من الهوية وعند تعارض حساب قائم اطلب إثبات ملكية الحساب. طبّق إعادة التعيين بمرة واحدة، وانتهاء الجلسات وفق سياسة الحساب. اختبر تساوي الرقم العددي للموظف والعميل.
- يتطلب CustomerAccount سجل Customer. اجمع الاسم والهاتف عند استكمال التسجيل وتحقق من الملكية قبل ربط سجل سابق. إذا كان الهاتف مستخدمًا من حساب قائم وجّه صاحبه إلى الدخول أو الاستعادة دون كشف بياناته. لا تستخدم البريد أو رقم الهاتف وحده للمطالبة بسجل سابق.
- عند شراء زائر، استخدم التطبيع الحالي وحل تعارض التسجيل المتزامن بإعادة قراءة السجل. ربط CustomerId تشغيلي للتوصيل فقط. لا تعدل اسم العميل القائم أو عنوانه، ولا تعرض تاريخه، ولا تخصم ائتمانه أو تضف مديونية عليه اعتمادًا على رقم أدخله زائر. تبقى بيانات المستلم لقطة منفصلة.
- فرع الموقع محدد من إعدادات الخادم. مرّره في نطاق الطلب إلى مرشحات DbContext وخدمات المخزون والتسعير. لا تسمح للعميل باختيار فرع داخلي أو تمرير حساب أو تعريفة أو سعر أو خصم موثوق. اختبر العامل الخلفي لكل فرع دون UserId موظف ودون صلاحية عامة للزائر.

## ٣. الطلب ومحاولات التسعير والتنفيذ

```mermaid
erDiagram
    WebOrders ||--|{ WebOrderAttempts : tries
    WebOrderAttempts ||--|| PriceDocuments : fixes
    PriceDocuments ||--|| WebBenefitReservations : holds
    PriceDocuments ||--|{ PriceLines : prices
    WebOrderAttempts ||--o| WebFulfillments : executes
    WebFulfillments ||--|| ShippingOrders : ships
    WebFulfillments ||--|{ WebFulfillmentLines : issues
    PriceLines ||--o| WebFulfillmentLines : identifies
    WebFulfillmentLines ||--o{ WebFulfillmentUnits : serials
```

| جدول مقترح | الحقول الأساسية والقيود |
|---|---|
| WebOrders | BranchId، Number فريد في الفرع، PublicId عشوائي فريد، CustomerId، AccountId? أو GuestSessionId? حصريًا، Status، SubmittedAtUtc، HoldMinutesSnapshot، ExpiresAtUtc، RowVersion. لا تُحذف هوية جلسة لها طلب عند انتهاء صلاحيتها. |
| WebOrderAttempts | OrderId، AttemptNo، WebOrderKey فريد، PriceDocumentId فريد، RateId، CompanyId، GovernorateId، AcceptedAtUtc، QuoteFingerprint، IsCurrent، بيانات المستلم والعنوان وواتساب. فريد (OrderId, AttemptNo) وفريد مرشّح لمحاولة حالية واحدة. لا تعدّل لقطات السعر والعنوان. |
| WebOrderLineSnapshots | AttemptId، PriceLineId فريد، ListingVariantId، ProductName، VariantLabel، SKU?، وصف سياسة الرد والضمان وقت الطلب. يثبت انتماء السطر لوثيقة المحاولة. الكميات والقيم من PriceLines. |
| WebOrderEvents | OrderId، AttemptId?، EventKey، Kind، FromStatus، ToStatus، OccurredAtUtc، ActorKind، StaffId?، AccountId?، Reason?. فريد (OrderId, EventKey). يسمي أحداث العامل والزائر دون انتحال موظف. |
| WebFulfillments | OrderId فريد، AttemptId فريد، ShippingOrderId فريد، ExecutedById، ExecutedAtUtc. يطابق مفتاح المحاولة ووثيقتها وعميلها وفرعها الشحنة. لا مراجع لفواتير كاشير. |
| WebFulfillmentLines | FulfillmentId، PriceLineId فريد، VariantId، Quantity، NetAmount، TotalCost، CostUnknown، SerialTracked. لقطة حسابات التنفيذ لكل بند بالكمية المتفق عليها. |
| WebFulfillmentUnits | FulfillmentId، FulfillmentLineId، ProductUnitId، Serial1Snapshot، Serial2Snapshot?، ActualCost، NetShare. مرجع مركب للسطر داخل التنفيذ، وفريد (FulfillmentId, ProductUnitId). لا تمنع بيع قطعة عادت في طلب لاحق. |
| WebStockLinks | FulfillmentLineId، FulfillmentUnitId?، ReturnLineId?، StockMovementId فريد، Quantity، Direction. اربط كل حركة فعلية بما يفسرها، بما فيها حركات القطع المنفردة. |

**قيود الربط.** قيد مركب يربط المحاولة بطلبها وفرعها، والتعريفة بالثلاثي (RateId, CompanyId, GovernorateId). تحقق من تطابق وثيقة قناة Web مع (BranchId, WebOrderKey, PriceDocumentId) تحت القفل. يظل AccountId فارغًا للزائر في وثيقة المجموعة ٦ وقد يكون CustomerId فيها فارغًا. يستخدم رأس الطلب والشحنة سجل العميل التشغيلي. تحقق من أرقام البنود حتى عند تكرار نفس المتغير كسطر عادي وإضافي. عند الحاجة إلى مفاتيح بديلة أضفها في ترحيل بعد فحص البيانات السابقة.

**حفظ التغيير المقترح.** تحفظ WebCheckoutQuotes بمعرّف عام عشوائي قصير الصلاحية ومالك موثوق، CartId ونسخته أو OrderId عند التعديل، ولقطة البنود والعنوان والشركة والتعريفة وبصمة المجموعة ٦ وExpiresAtUtc وAcceptedAtUtc?. تبقى النسخة المقترحة منفصلة عن المحاولة المحجوزة. يمنع فهرس فريد على AcceptedQuoteId في WebOrderAttempts قبول المعاينة نفسها مرتين. لا تعِد استعمال معاينة منتهية أو تخص هوية أخرى. لا تُخزّن أكواد القسائم بنص واضح في سجلات النشاط.

### الانتقالات التي يتحكم فيها الطلب

| البداية | الأمر | الأثر عند نجاح المعاملة |
|---|---|---|
| سلة | معاينة | WebCartPricing.QuoteCartAsync بفرع الخادم ورسم التعريفة. لا حجز ولا رقم W. |
| سلة وافق عليها العميل | إرسال | ReserveBenefitsAsync بمفتاح UUID للمحاولة والبصمة المقبولة وموعد UTC ثابت. إنشاء الطلب Pending ورقم W ولقطات البنود. |
| Pending | رفض، إلغاء قبل الاعتماد أو انتهاء | ReleaseBenefitsAsync مرة واحدة ثم Rejected أو Cancelled أو Expired. يسجّل أي رد مستحق منفصلًا. |
| Pending | تغيير مؤثر | حرر المحاولة وأزل صفة الحالية عنها وسجّل AwaitingApproval. لا تتراجع عن الإفراج لمجرد إرجاع رسالة تطلب موافقة. احفظ الانتقال بنجاح. |
| AwaitingApproval | موافقة جديدة قبل الموعد الأصلي | محاولة جديدة ومفتاح جديد ونفس W والمهلة الأصلية. تحقق من البصمة والمخزون من جديد. بعد الموعد تنتهي بلا تحرير مزدوج. |
| Pending | اعتماد | ConfirmBenefitsAsync ثم استهلاك الحجز وإصدار البضاعة وحفظ القطع وإنشاء الشحنة Ready. تصبح حالة الطلب Fulfilled بعد نجاح الكل. |
| Fulfilled | إرسال أو تسليم أو رفض | تُقرأ مرحلة التوصيل من ShippingOrders وأحداثها. لا تحتفظ بحالة توصيل ثانية تتسابق مع خدمة الشحن. |
| منفّذ قبل الإرسال أو مرتجع معتمد | تصحيح | سجل تصحيح المزايا وحركة البضاعة والرد المستحق. اشتق حالة الرد الجزئي أو الكامل من كميات التصحيحات والتسويات. |

تتضمن بصمة المجموعة ٦ الرسم ولا تثبت وحدها عنوان المستلم أو هوية الشركة أو إصدار التعريفة. اربط موافقة العميل بمعاينة خادمية تشمل هذه البيانات ونسخة السلة، واطلب إعادة الموافقة عند تغيرها. اقفل التعريفة وأعد فحصها عند الإرسال والاعتماد. راعِ أن المخزون المحجوز للطلب يخصه عند الاعتماد، فلا تعاود اختبار الكمية كشراء جديد أو استهلاك الحصص مرتين.

**عامل انتهاء الحجز.** فهرس (Status, ExpiresAtUtc, Id)، ووقت النهاية = وقت الإرسال الناجح + المدة المحفوظة، حتى خلال تغيّر توقيت القاهرة. عند أو بعد الموعد يمتنع التأكيد ولو لم يعمل العامل بعد. يقرأ العامل دفعات صغيرة ويعالج كل طلب في معاملة مستقلة بعد إعادة قراءة حالته تحت القفل. يُعاد تشغيله بعد الانقطاع، ويكشف تقرير المتابعة أي حجز تجاوز موعده. العامل لا يلغي دفعة مؤكدة ولا يحوّل الإثبات تلقائيًا إلى قبض.

## ٤. إثبات المحفظة والأموال والمرتجعات

```mermaid
erDiagram
    WebOrders ||--o{ WebPaymentProofs : receives
    WebPaymentProofs ||--o| WebReceipts : approved
    WebReceipts ||--|| MoneyTransactions : posts
    WebOrders ||--o{ WebCorrections : corrects
    WebCorrections ||--o{ WebReturnLines : returns
    WebReturnLines ||--o{ WebReturnUnits : verifies
    WebOrders ||--o{ WebRefundDues : owes
    WebRefundDues ||--o{ WebRefundPayments : pays
    WebRefundPayments ||--|| MoneyTransactions : posts
```

| جدول مقترح | البيانات والقيود |
|---|---|
| WebPaymentProofs | OrderId، MediaId فريد لصورة خاصة، DeclaredAmount موجب، TransferReference، NormalizedReference، DestinationWalletId، SubmittedAtUtc، Status، ReviewedById?، ReviewedAtUtc?، DecisionReason?، RowVersion. يحتفظ بكل تقديم منفصل. |
| WebReceipts | OrderId، ProofId فريد، WalletAccountId، NormalizedReference، Amount موجب، MoneyTransactionId فريد، VerifiedById، PostedAtUtc. تفرد المرجع المعتمد في نطاق المحفظة، بما يشمل الطلبات الأخرى. |
| WebCorrections | OrderId، FulfillmentId، ShippingOrderId، ShipmentReturnId?، CorrectionKey فريد في الطلب بطول يلائم WebCorrectionKey، Kind، GoodsRefund، DeliveryFeeRefund، RefusalCharge، ActorId، PostedAtUtc، Reason. |
| WebReturnLines | CorrectionId، FulfillmentLineId، Quantity، Disposition، NetRefund، RestoredCost، CostUnknown. فريد للبند والتصرف ضمن التصحيح. |
| WebReturnUnits | ReturnLineId، FulfillmentUnitId فريد. يطابق السيريالين والقطعة المنفذة وتوزيع نصيب الخصم والتكلفة. |
| WebRefundDues | OrderId، SourceEventId، CorrectionId?، ReasonKind، DueAmount موجب، CreatedAtUtc. فريد لمصدر الاستحقاق والسبب. يشمل انتهاءً بعد دفع أو فرق تسعير أو مرتجعًا. |
| WebRefundPayments | DueId، PaymentKey فريد، Amount موجب، AccountId المالي، ShiftId?، MoneyTransactionId فريد، PostedAtUtc، ActorId، Reference. المستحق المتبقي = المستحق − مجموع الدفعات الصحيحة. |
| WebRefusalBalances | CorrectionId فريد، ChargeAmount، AppliedFromPrepayment، RemainingDue، ResolutionEventId?. عند عدم كفاية المقدم يُعرض المتبقي للمراجعة. لا ترحيل إلى ذمة هاتف غير موثّق. |

### من الصورة إلى قيد المحفظة

1. يُسمح بالرفع لصاحب طلب مؤهل عبر جلسة الحساب أو جلسة الشراء أو جلسة تحقق خاصة بالإثبات. لا يمنح رابط المتابعة للقراءة أو رابط التقييم حق رفع أو تحميل إثبات. تحقق من نوع الملف الفعلي والحجم والأبعاد وفك الصورة، وأزل البيانات الزائدة قبل الحفظ. استخدم تخزينًا خاصًا خارج مجلد الملفات العامة وتخلص من الرفع اليتيم. لا تقبل مسار تخزين يختاره العميل.
2. يتأكد الموظف من المبلغ والمرجع والمحفظة في كشف الوصول الفعلي. عند عدم التطابق يرفض بسبب ويُتاح إثبات جديد. لا يحجز الرفض رقم العملية إلى الأبد. يقفل الاعتماد الطلب والإثبات والمحفظة ويفحص تفعيل الفرع ونشاط الحساب وإجمالي المقبوض ونطاق المرجع. تُسجّل المراجعة والقبض وقيد المال في معاملة واحدة. ينجح اعتماد واحد فقط عند التنافس على نفس المرجع.
3. وسّع MoneyPostingService بنوعي حركة مستقلين للموقع، مثل WebReceipt وWebRefund، بعد حصر قيم التعداد وترحيل قيود النوع والعكس واختبارات التقارير. القبول يضيف قيد Receipt موجبًا واحدًا، والرد المنفذ Payment سالبًا واحدًا. تحظر الحركة العامة عكسهما خارج المستند الأصلي. استخدم نفس قواعد الحساب والوردية والرصد والتسلسل في المجموعة ٥. لا تدرج قيمة المقدم مرة أخرى عند التأكيد.
4. قبل الاعتماد احسب PaidAtDispatch من قبض موثّق مخصص للطلب بعد تسوية الفروق. في النسخة المقترحة CreditOffset يساوي صفرًا. احسب CodExpected = Total − PaidAtDispatch. ارفض ناتجًا سالبًا. الحساب لا يُنشئ ائتمانًا للزائر. إذا ثبت تحويل بعد خروج الشحنة، يسجل قبض استثنائي مع مبلغ واجب التسوية أو الرد دون تغيير COD بأثر رجعي.
5. في الرد النقدي يلزم درج مطابق لوردية مفتوحة. للرد بالمحفظة يلزم حساب فعّال وتوفر الرصيد. اقفل الاستحقاق قبل الصرف، وامنع مجموع دفعات يتخطى قيمته. يبقى المستحق ظاهرًا إذا تعذر الصرف. تُثبت دفعة الرد بعد التحقق من التنفيذ الفعلي، ولا يعاد إرسال تحويل خارجي آليًا بسبب انقطاع اتصال.

### التنفيذ والشحن وفحص المرتجع

- استخدم `IStockRowLock` و`ISerialLock` ومسار الحركات القائم. عند التأكيد يحافظ ConfirmBenefitsAsync على الحجز. في نفس المعاملة وتحت نفس الأقفال، حرر كمية هذا الحجز من ReservedQuantity عبر خدمة المخزون ثم نفّذ SaleOut من Goods عبر MoveAsync بمصدر DocumentType.WebOrder ومرجع الطلب وبنده، بلا سماح بالبيع فوق المتاح. يمكن جمع الخطوتين في عملية واحدة داخل الخدمة. لا تستدع ReleaseBenefitsAsync على حجز مؤكد.
- ربط القطعة يثبت ProductUnitId والفرع والمتغير وحالة البيع وصحة السيريالين وتكلفتها الفعلية، ويمرر قطعة لكل سطر حركة. للبضاعة العادية تثبت تكلفة الفرع وقت التنفيذ. احفظ حالة التكلفة غير المعروفة، ووزع القروش على القطع بما يطابق الصافي. يظل مجموع التنفيذ مطابقًا لكل PriceLine.
- أنشئ ShippingOrder بمصدر Web وSaleInvoiceId فارغ وWebOrderKey وPriceDocumentId من المحاولة المنفذة. أعد استخدام فهارس التفرد الموجودة ولقطات المستلم والتعريفة والمبالغ وحدث Created. استخدم رقم SH في النهاية. يحتفظ الإرسال والتسليم بمعاملاتهما الحالية وتفرد حدث التسليم. لا ينشئ تأكيد الطلب سند توريد للشركة.
- في الإلغاء قبل الإرسال تأكد من أن القطع ما زالت في حيازة المحل، وألغِ شحنة Ready وردّ المخزون بمعاملة التصحيح. بعد الإرسال يسلك الرفض مسار ShipmentReturn حتى وصول الطرد وفحصه. وسّع ShippingReturnInspectionService ليقرأ وحدات WebFulfillmentUnits عوضًا عن المصفوفة الفارغة لمسلسلات الموقع، وحافظ على مسار الكاشير القائم.
- عند الرفض احفظ تكلفتي الذهاب والرجوع الفعليتين وقيد الشركة مرة واحدة. عند تحميل العميل التكلفة بقرار المالك يُخصم ما يغطيه المقدم المصرح به من رده، والباقي يظهر للمراجعة. لا تفترض قبض COD لشحنة مرفوضة. مثال، مقدم ٣٠٠ وتكلفة ذهاب ٦٠ وعودة ٠ ينتجان ردًا مستحقًا ٢٤٠ إن تحملها العميل، أو ٣٠٠ إن تحملها المحل.
- بعد التسليم يسمح بمرتجع جزئي أو كامل ضمن سياسة المنتج. لا تغيّر حالة الشحنة المسلّمة إلى رفض. اقفل سطور التنفيذ واحسب الكميات التراكمية وتحقق من المتبقي لكل قطعة. احسب رد السطر من صافي السعر التاريخي وتخصيص الخصم، ورد الشحن وفق القرار المخوّل وبحد الرسم المتبقي. أعد الصالح إلى Goods والتالف إلى Damaged. لا تعِد الناقص أو غير المطابق إلى الرف.
- تستدعي المعاملة `WebOrderBenefits.RecordOrderCorrectionAsync` بمفتاح ثابت وكميات تراكمية حسب LineNo، أو إلغاء كامل. تخزّن حركة المخزون والاستحقاق مرة واحدة. يثبت ShipmentReturn.WebCorrectionKey في حالة الرفض عند اكتمال الفحص. يُربط كل مرتجع اعتيادي بشحنته وتصحيحه المستقل. لا تضاعف ردود الحقوق أو الأرصدة عند إعادة الطلب.

## ٥. الوصول والتقييم والمحتوى

| جدول مقترح | البيانات والقيود |
|---|---|
| WebGuestGrants | OrderId، Purpose، TokenHash فريد، IssuedAtUtc، ExpiresAtUtc، RevokedAtUtc?، UsedAtUtc?. غرض متابعة أو تقييم أو جلسة محددة بعد تحقق. تحقق من نطاق كل عملية قبل إصدار البيانات. |
| WebPhoneChallenges | OrderId، Purpose، ProtectedCode، ExpiresAtUtc، AttemptCount، ConsumedAtUtc?، SupersededAtUtc?. إرسال الكود للهاتف المحفوظ في المحاولة المقبولة فقط، وإبطال التحدي السابق عند الاستبدال. |
| WebRequestKeys | BranchId، PrincipalKind، PrincipalKey، Operation، ClientKey، RequestDigest، ResourceId?، ResultCode. فريد في نطاق الفرع والهوية والعملية والمفتاح. يحتفظ بمرجع النتيجة دون روابط دخول أو أكواد أو ملفات. |
| WebReviews | OrderId، Kind، ProductId?، Stars، ServiceStars?، DeliveryStars?، Comment?، CreatedAtUtc، HiddenAtUtc?، HiddenById?، Reason?. فهرس فريد للمتجر حسب الطلب وآخر للمنتج حسب (OrderId, ProductId). الدرجات من ١ إلى ٥. |
| WebPages | BranchId، Slug فريد بالفرع، Title، CoverMediaId?، RuleKind، CategoryId?، BrandId?، TakeCount، SortOrder، IsPublished. قائمة شروط مسموحة وتصفية ديناميكية للمنشور. لا استعلامات نصية من المستخدم. |
| WebVideos | BranchId، YouTubeUrl، Position، SortOrder، DurationSeconds، IsActive. خزّن رابط فيديو متحققًا منه فقط. |
| WebContactMessages | BranchId، SenderName، ReplyTo، Body، Status، CreatedAtUtc، SentAtUtc?، ProviderReference?. بريد الوجهة ثابت من إعدادات المتجر. |
| WebOutbox | BranchId، EventKey فريد، Kind، ProtectedPayload، NextAttemptAtUtc، Attempts، SentAtUtc?، LastErrorCode?. تُكتب مهمة الإرسال مع الحدث وتُرسل بعد الاعتماد. أوقف إعادة المحاولة عند انتهاء صلاحية الرسالة. |

لا يُخزّن رابط الزائر أو الكود بنص مكشوف في السجلات. يستخدم الرابط قيمة عشوائية قوية عبر مكتبات المنصة ويُستبدل بجلسة محدودة. عند ضياع استجابة الإرسال يستعيد صاحب الجلسة نتيجة الطلب نفسها ويستطيع إصدار رابط بديل يبطل السابق. أعد ردًا موحّدًا لطلب الكود، وحدّ من الإرسال والمحاولات، واستبعد بيانات الهاتف والعنوان من نتائج البحث العامة. قناة التواصل مع المحل وسيلة مساعدة لا تتجاوز التحقق من الهوية.

تتحقق قراءة الطلب من صاحب الحساب أو من صلاحية وصول صادرة لهذا الطلب بعينه. لا يكفي W أو PublicId. بعد إثبات التسليم فقط يتحقق التقييم من نوعه والبنود المسلّمة غير المرتجعة كليًا. تعرض الآراء المنشورة دون هاتف أو عنوان أو رقم طلب. لا يعني تعدد الألوان أو طرق الدخول استحقاق تقييمات مكررة.

## ٦. عقد API المقترح

كل المسارات تحت `/api/v1`. الرموز بين الأقواس معرفات عامة أو معرفات داخلية حسب نطاق الشاشة. استخدم نمط الأخطاء والتصفح وNoStore للبيانات الخاصة. ثبّت الأسماء الفعلية في عقد تسليم Angular بعد التنفيذ.

| النطاق | أمثلة المسارات | التحقق |
|---|---|---|
| عام | GET /store/categories، /store/products، /store/products/{slug}، /store/suggestions، /store/pages/{slug}، /store/videos | النشر والفرع وحظر المعلومات الداخلية |
| عميل | POST /store/auth/register، /login، /google، /forgot-password، /reset-password، /refresh، /logout تحت auth. GET وPOST /store/me/addresses و/store/me/favorites | حساب CustomerAccount فقط |
| السلة | GET /store/cart، PUT وDELETE /store/cart/items/{id}، POST /store/checkout/quote | جلسة زائر أو حساب. الأسعار المحسوبة من الخادم |
| الطلب | POST /store/orders، GET /store/orders/{publicId}، POST /store/orders/{publicId}/accept-quote أو /cancel أو /payment-proofs | تحقق الملكية ونطاق الإجراء. تتطلب إعادة الإرسال نفس المفتاح والمحتوى |
| الزائر | POST /store/access/redeem، /store/access/request-code، /store/access/verify-code | مرجع خاص أو تحقق للهاتف المقيد بالطلب. لا بيانات شخصية في الرابط |
| الرأي والتواصل | POST /store/orders/{publicId}/reviews، GET /store/products/{slug}/reviews، POST /store/contact | استحقاق موحّد للتقييم وحدود للإرسال |
| الإدارة | /web-admin/dashboard، /products، /categories، /pages، /videos، /settings تحت web-admin | WebDashboard.View وصلاحيات WebProducts وWebCategories وWebPages وVideos. إعداد الفرع والمهلة للمالك |
| التشغيل | GET /web-admin/orders، POST /web-admin/orders/{id}/confirm أو /reject أو /requote أو /review-link | WebOrders.View أو Update أو Approve بحسب الفعل. لا يكفي الاطلاع للاعتماد |
| الدفع والرد | POST /web-admin/proofs/{id}/approve أو /reject، /web-admin/orders/{id}/returns، /web-admin/refunds/{id}/pay | صلاحيات مستقلة مقترحة للمراجعة والاعتماد والمرتجع والصرف، مع تحقق من الفرع والحساب |
| الشحن | /web-admin/deliveries مع أوامر الإرسال والتسليم والرفض والفحص | Deliveries.View وApprove وConfirmCollection حسب الأمر. قرار تحميل خسارة الرفض للمالك فقط |
| إدارة التقييمات | GET /web-admin/reviews وPOST /web-admin/reviews/{id}/hide | Reviews.View وReviews.Delete للإخفاء المسبب، مع سجل نشاط |

**الحد الأدنى لعقد الإرسال.** يرسل العميل cartVersion ومرجع المعاينة المقبولة وبصمتها وبيانات التسليم واختيار وسيلة الدفع. يثبت الخادم تفاصيل المعاينة المطابقة ويحفظ بصمة الطلب ونسخة الإعدادات. يعيد publicId وnumber وstatus وexpiresAtUtc وgoodsNet وdeliveryFee وtotal وverifiedPaid وcodExpected المتوقع ووسائل المتابعة. يفصل الرد بين المقدم المعلن والمعتمد. لا يكشف MinimumUnitPrice أو التكلفة أو تفاصيل قيود الشركة.

**التعارضات.** تغير السعر أو التوافر أو نسخة السلة يستدعي معاينة صريحة. أعد نطاق خطأ مفهومًا مثل web_quote_changed أو web_hold_conflict أو حالة مراجعة التحصيل القائمة. إعادة المفتاح بمحتوى مختلف تُرفض. لا يعيد مسار الإعادة بيانات لمالك اختلفت صلاحيته.

## ٧. الأقفال ومنع تكرار الأثر

- تنسّق خدمات الطلب المعاملة. تُستخدم معاملة الفلتر في أفعال الموظفين الموسومة [Idempotent]. للعميل والزائر نفّذ معاملة مماثلة مسوّرة بالمفتاح والهوية الموثوقين. تُحفظ نتيجة النجاح مع الأثر. استخدم تفردًا دائمًا لطلب الإرسال ومحاولته حتى بعد تنظيف مفاتيح الإعادة، بقيد فريد على (BranchId, SubmitPrincipal, SubmitKey) في WebOrders مع SubmitDigest ومقارنة المحتوى. لا تحفظ أسرار الاستجابة في سجل الإعادة.
- احتفظ بترتيب ADR-0007. عند اجتماع الموارد ابدأ بالوردية إن وُجدت ثم السيريالات ثم مخزون وتكلفة الفرع والشركة بترتيب المشروع، ثم نطاق التعريفة والشركة والمحافظة عند التسعير، ثم المستندات المرجعية. ثبّت داخل المراجع الفواتير الأصلية ثم طلبات الويب ثم الشحنات، كل مجموعة تصاعديًا. تسبق وثيقة السعر العروض ثم القسائم والاستخدامات. تتبعها الأرصدة اللازمة وحساب المال ثم الترقيم. راجع جميع مسارات الموارد المشتركة قبل تثبيت تعديل ADR.
- استخرج مفاتيح البنود بقراءة أولية، ثم اقفل الموارد المطلوبة وأعد قراءة النسخة والمحاولة. عند التأكيد أو الإفراج اقفل مخزون البنود قبل رأس الطلب لأن خدمة المزايا قد تطلب المخزون. لا تنتظر قفل مخزون جديد وأنت تحمل قفل رأس سبق أخذه بترتيب عكسي. عند تغير مجموعة البنود أعد المحاولة بمعاملة جديدة.
- وسّع ShippingOrderLocks وموضع القفل الجماعي في CarrierSettlementService معًا ليقفلا مرجع الويب قبل الشحنة عندما يلزم ذلك. اختبر التسوية المختلطة. تحافظ ShippingDispatchService وShippingDeliveryService على ملكية معاملتيهما، وتكتب أي أحداث طلب مطلوبة داخلهما. تجنب تغليفهما بمعاملة إضافية. مسار مراجعة مبلغ التسليم يحفظ حدث المراجعة دون قيد تسليم.
- ترقيم W عند الإرسال وSH عند التنفيذ باستخدام IDocumentNumberService وDocumentType القائمين. يُستدعى الترقيم بعد التحقق والأقفال اللازمة وفي نهاية المعاملة. عند فشل الحفظ يُلغى الأثر ويتخلص المستدعي من السياق المتعثر. عند deadlock 1205 تعاد المحاولة بنفس المفتاح. لا تُرسل رسائل خارجية قبل الاعتماد.

## ٨. مطابقة البيانات وضوابط الإقفال

1. أضف إلى AppDbContext وIAppDbContext وخرائط EF وعزل الفروع كل كيان جديد بحسب مسؤوليته. طبّق IAppendOnly وحماية SQL من التعديل والحذف على الأحداث ولقطات البنود والتنفيذ وروابط حركات المخزون والقبض والتصحيحات والردود. افصل سجل قرار الإثبات عن حالته الحالية في سجل الأحداث. احمِ اللقطات الثابتة في الجداول المتغيرة. حدّث 01-app-login.sql واختبر بحساب التطبيق.
2. قبل فرض مراجع جديدة افحص وثائق Web وحجوزات أو شحنات الاختبار القديمة. لا تنشئ مالكًا أو تنفيذًا أو قيدًا افتراضيًا لاستكمال بيانات مجهولة. افصل تقرير السجلات السابقة وحدد مسار معالجتها وتاريخ بدء التتبع.
3. أضف `docs/deploy/sql/06-group9-web-reconcile.sql` للقراءة على نسخة متسقة. طابق الطلب ومحاولته ووثيقته ومالكه ولقطات التنفيذ والشحنة. قارن مجموع حجوزات المخزون القائمة بما يخص الويب بعد حصر أي مصادر أخرى. اكشف التكرار والدفعات غير المرتبطة والتجاوز في الرد والكميات والقطع وأخطاء المعادلة.
4. افصل فروق السلامة عن قائمة المتابعة التشغيلية التي تشمل الحجوزات المتأخرة والإثباتات المعلقة والاستردادات الواجبة ومشاكل الرسائل. اختبر بيانات سليمة وحالات خلل متعمد في قاعدة تجريبية. شغّل مطابقة المجموعات ٥ و٦ و٧ مع مجموعة ٩، وتحقق من استمرار استقلال المجموعة ٨.
5. اختبر زائرًا وحسابًا بقسيمة، وآخر قطعة بالتزامن مع الكاشير، ومحاولتين بالمفتاح نفسه، واعتمادين لنفس إثبات، والتأكيد أمام الانتهاء، ورفضًا أمام التسليم، وفشلًا بعد خصم المخزون وقبل إنشاء SH. تطابق الحالة بعد التراجع حالة ما قبل الطلب حتى إن نفّذت خدمة داخلية SaveChanges.
6. اختبر مرتجعًا تراكميًا لسطر من ثلاث قطع. إرجاع واحدة ثم اثنتين إضافيتين يرسل ١ ثم ٣ إلى خدمة المزايا، بينما حركتا الرد الفعليتان ١ ثم ٢. اختبر سيريالًا من طلب آخر، وقطعة تالفة، وردًا كاملًا بعد انتهاء القسيمة، وإعادة الرسالة بعد نجاحها.
7. طابق ربح الموقع من صافي البضاعة المسلّمة وتكلفة التنفيذ التاريخية والتصحيحات. أدخل رد رسم توصيل الموقع مرة واحدة فقط إلى ShippingProfit، وتحقق من تقرير الكاشير المفلتر ومن الطلبات العابرة لفترتين. المقدم وتوريد الشركة حركتا مال مستقلتان عن إثبات إيراد البضاعة.
8. أعد تجربة الاسترجاع والترقية وصلاحيات حساب التطبيق على نسخة من الاستضافة بعد تحديدها. اختبر إعداد Google والبريد وإرسال الكود وخصوصية الصور واستئناف العامل بعد الانقطاع، وسجّل ما جُرّب فعليًا قبل اعتبار الموقع جاهزًا للإطلاق.

## سجل النموذج المنفذ عند الإقفال

يمتد تنفيذ EF من `AddWebStoreFoundation` إلى `AddWebContent`. يرتبط `WebOrderAttempts` بوثيقة التسعير، ويربط `WebFulfillments` محاولة التنفيذ بشحنة الموقع ويحفظ بنودها وسيريالاتها في `WebFulfillmentLines` و`WebFulfillmentUnits`. تحفظ التصحيحات المعتمدة في `WebCorrections` و`WebReturnLines` و`WebReturnUnits`. يربط `WebReceipts` قبض المحفظة بقيد المال، ويثبت `WebRefundDues` الالتزام و`WebRefundPayments` الدفع الفعلي و`WebRefusalBalances` المقاصة. راجع [مطابقة SQL](../deploy/sql/06-group9-web-reconcile.sql) و[سجل الإقفال](../plans/GROUP-09-CLOSURE.md).
