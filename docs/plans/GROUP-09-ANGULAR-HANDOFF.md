# تسليم متجر الويب إلى Angular

مرجع المتطلبات والاختبارات [إقفال المجموعة 9](GROUP-09-CLOSURE.md). البادئات `/api/v1/store` للمتجر و`/api/v1/web-admin` لإدارة الموقع. اشتق أنواع الاستجابة والطلبات من OpenAPI في بيئة التطوير. رقم W للعرض، ومعرّف UUID العام لمسارات العميل، والمعرّف العددي لمسارات الإدارة. حافظ على أنواع المعرّفات عند الربط بين القوائم والتفاصيل.

## المتجر

| الشاشة | المسار والتعامل |
| --- | --- |
| الكتالوج | `GET /store/categories` و`GET /store/products`. استخدم فلاتر القسم والماركة والميزانية وخيارات الفرز ومعاملات الصفحات كما في [البحث](../deploy/WEB-CATALOG-DISCOVERY.md). تفاصيل المنتج بالـ slug، والمتغير والصورة والسلة ترتبط بـ `listingVariantId`. |
| الحساب | `/store/auth` للتسجيل والدخول والتجديد والاستعادة وGoogle، و`/store/me/addresses` للعناوين مع `rowVersion` عند التحديث. اعزل Bearer العميل عن جلسة الموظف وأرسل `X-Client-Type: web` مع التجديد والخروج. استخدم HTTPS لتمرير كوكي التجديد. [عقد الحساب](../deploy/WEB-CUSTOMER-AUTH.md) |
| السلة | ابدأ بـ `GET /store/cart` ليحصل الزائر على كوكي الجلسة. أرسل `X-Client-Type: web` في كتابات الزائر واستخدم الكوكي. بعد تسجيل الدخول اعرض معاينة الدمج واطلب التأكيد باستخدام نسختي السلتين. عند تعارض النسخة أعد القراءة واعرض المعاينة الجديدة. [عقد السلة](../deploy/WEB-CARTS.md) |
| الإتمام | أرسل `cartVersion` كما رجع من الخادم، والعنوان المحفوظ أو البيانات المباشرة، والقسيمة للحساب أو العرض الإضافي عند اختياره. اعرض السعر من المعاينة مع التعريفة والإجمالي وتاريخ الانتهاء. المعاينة صالحة ١٥ دقيقة. [عقد المعاينة](../deploy/WEB-CHECKOUT.md) |
| الطلب | أرسل `quoteId` إلى `POST /store/orders` بنفس الهوية. استخدم `Idempotency-Key` ثابتًا لنفس الطلب عند إعادة المحاولة، ومفتاحًا جديدًا لمعاينة مختلفة. اعرض الموعد من `expiresAtUtc`. عند `AwaitingApproval` اعرض السعر المقترح واطلب قبولًا صريحًا عبر `accept-quote`. [حالات الطلب](../deploy/WEB-ORDER-LIFECYCLE.md) |
| إثبات الدفع | اعرض وجهات `payment-wallets` وأرسل multipart إلى `payment-proofs` بالحقول `file` و`walletId` و`amount` و`transferReference` ومفتاح إعادة المحاولة. اعرض حالة المراجعة من قراءة الطلب أو قائمة الإثباتات. [عقد الإثباتات](../deploy/WEB-PAYMENT-PROOFS.md) |
| التتبع والمراجعات | استعمل جلسة المالك أو `X-Order-Grant` في المسار المناسب. احتفظ بسر الرابط في fragment، واعرض خيارات الاستعادة والهاتف حسب العقد. اقرأ `review-products` قبل إتاحة تقييم المنتجات. اعرض نصوص التعليقات كنص. [عقد التتبع والمراجعات](../deploy/WEB-REVIEWS.md) |
| الصفحات والتواصل | اعرض صفحات `pages` وفيديوهات `videos` حسب الموضع والترتيب ومدة العرض. أرسل `submissionId` ثابتًا عند إعادة محاولة نفس رسالة التواصل واعرض حالتها من `contact/{submissionId}`. [عقد المحتوى](../deploy/WEB-CONTENT.md) |

## إدارة الموقع

- اعرض صلاحيات الموظف وملخص الفرع من `GET /web-admin/dashboard`. اربط ظهور الإجراءات بالصلاحيات، وتعامل مع رفض الـ API عند تغيير الفرع أو الصلاحية أثناء العمل.
- في قائمة الطلبات استعمل `fulfillment-lines` لعرض البنود و`units` لاختيار السيريالات المطلوبة، واعرض أثر التأكيد أو المعاينة الجديدة التي يرجعها. استخدم مسارات `shipping-orders` للإرسال والتحصيل والفحص وفق [عقد التنفيذ](../deploy/WEB-FULFILLMENT.md) و[عقد الشحن](../deploy/WEB-SHIPPING.md).
- شاشة الإثباتات تعرض الصورة الخاصة عبر طلب مصادق. اربط قبول الإثبات بالسند الذي يرجعه الخادم. بين المبلغ المستحق والمبلغ المدفوع وأي مقاصة، واحتفظ بـ `correctionKey` أو `paymentKey` مع مفتاح الطلب لنفس العملية. [المرتجعات](../deploy/WEB-DELIVERED-RETURNS.md) و[الرد المالي](../deploy/WEB-REFUNDS.md)
- اعرض التقارير حسب الفرع وتاريخ العمل. اجعل حقول القبض ورد الأموال والتسوية مستقلة عن الإيراد والربح في العرض. [عقد التقارير](../deploy/WEB-REPORTING.md)

اربط رسائل الواجهة بكود الخطأ الذي يرجعه الخادم. اعرض إعادة تسجيل الدخول عند `401`، وعدم إتاحة الإجراء عند `403`، واطلب تحديث البيانات عند تعارض النسخة أو التسعير. اعرض المعاينة الجديدة قبل إعادة الإرسال إذا تغيّر الطلب.

## Backend readiness F1 - Safe rendering contract

- Every user/admin-supplied text field is plain text, including product and category
  names, descriptions, page titles, review comments, contact names/messages and
  activity/audit strings. Use Angular interpolation or textContent; do not insert
  them into innerHTML, outerHTML, document.write, script, CSS, or event attributes.
  JSON escaping is transport encoding, not a sanitizer after JSON is decoded.
  Do not call bypassSecurityTrustHtml for API/user strings, or HTML-decode them again.
- No rich HTML editor or arbitrary HTML/iframe content is supported by the current
  API. If rich content is later required, agree a separate allowlisted sanitizer
  and content contract before implementation.
- Bind external navigation URLs through normal URL-safe bindings. For video iframe
  resource URLs, validate the exact HTTPS origin https://www.youtube-nocookie.com
  and path /embed/<11 ASCII letters, digits, dash or underscore>; reject credentials,
  ports other than 443, query/fragment, extra path and non-matching IDs. Construct
  the resource URL locally from that ID and only mark that constructed value as
  trusted if Angular requires it. Never trust a raw supplied URL or HTML snippet.
- The frontend CSP must be separate from the API CSP: restrict script/style/connect
  sources to the actual deployed application, and frame-src to the required video
  origin. Do not allow unsafe-inline or unsafe-eval without a separately reviewed
  need. Test actual frontend rendering, including the stored text fixture and video
  URLs, in the Angular delivery phase. These backend tests do not execute a browser DOM.
- The contact delivery gateway must render sender/body as text (or context-encode
  them if building an HTML email); never treat those fields as markup or headers.

### Web fulfillment with pending payment proof

If confirmation returns HTTP 409 with `web_order_payment_proof_pending`, refresh proof status and send authorized staff to the order's proof review. After review, retry the same confirmation payload and idempotency key. Display prepaid and remaining COD from the confirmation result.

### Staff order details

GET `/api/v1/web-admin/orders/{id}` takes the numeric ID from the staff
order list. It requires WebOrders.View and uses the existing branch scope.
The response includes the order state, latest accepted attempt and reservation,
line snapshots, shipping quote, payment totals, pending-proof indicator, and
shipment when available. An attempt can be inactive while an updated quote is
awaiting acceptance. Use the receipt and proof endpoints with their dedicated
permissions for individual payment records. This summary omits customer
contact details, account and session IDs, and proof contents.

### My orders

GET `/api/v1/store/orders?pageSize=20` requires a customer session and lists
orders for that account in the active store branch, newest order ID first.
It returns `items` with the public ID, order number, status, submission time
and latest accepted total, plus a nullable `nextBefore`. Pass that UUID as
`before` with the same page size to continue. Valid sizes are 1 through 100.
A cursor outside the current account and branch returns 404. Open the existing
GET `/api/v1/store/orders/{publicId}` for details.

### Favorites pages

Call GET `/api/v1/store/me/favorites/page?pageSize=20` with the customer
session. Append `items` to the list and save the response's `next` cursor.
For the next request, send `next.createdAtUtc` as `beforeCreatedAtUtc` and
`next.id` as `beforeId`. Preserve the full timestamp string and let the
HTTP client URL-encode it. Stop when `next` is null. Restart from the first
page after switching account or branch. Add and remove favorites by listing
ID using [the existing endpoints](../deploy/WEB-CARTS.md).

### Delivery address proposal

Use the existing staff requote action with an optional address object
containing governorateId, city, and address. Show the accepted address and
the proposed address separately while awaiting approval. The customer accepts
the proposal by quote ID. After a conflict, refresh the order and keep the
customer on the review screen. A retry of the same acceptance keeps the same
idempotency key. The order number and original expiry stay fixed.
