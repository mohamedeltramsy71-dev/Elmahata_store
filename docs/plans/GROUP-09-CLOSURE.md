# إقفال المجموعة 9 — متجر الويب

## أدلة التنفيذ

انتهت مراحل التنفيذ والتحقق من 0 إلى M2 عند دمج [PR #116](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/116) في `1e2f1ef`. آخر تشغيل Release موثّق قبل الإقفال نجح دون تحذيرات، وفحص EF أكد تطابق النموذج مع آخر ترحيل. نجح ١٥٦٥ اختبارًا (١٣ معماريًا، ٤٢٤ وحدات، ١١٢٨ تكاملًا). نجحت فحوص Build and test وSecret scan على push وpull_request. سجل مرحلة N موجود في [طلب الإقفال](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pulls?q=is%3Apr+head%3Agroup9%2Fphase-n-closure).

المسارات التالية تحت `/api/v1`. عمود التحقق يربط متطلبات الخطة باختبارات الميزة أو الرحلة الأقرب إليها. تفاصيل الطلبات والحالات في [تسليم Angular](GROUP-09-ANGULAR-HANDOFF.md).

| المطلب | الميزة | مسار API | التحقق | PR |
| --- | --- | --- | --- | --- |
| WEB-01 | لوحة الإدارة | `GET /web-admin/dashboard` | staff, report | [#97](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/97)، [#114](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/114) |
| WEB-02 | اختيار ما تم شراؤه والنشر | `GET /web-admin/products/candidates ، POST /web-admin/products/{id}/publish` | publish | [#98](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/98)، [#115](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/115) |
| WEB-03 | صور المنتج والألوان | `/web-admin/products/{id}/images ، GET /store/products/{id}/images` | publish | [#99](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/99)، [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100) |
| WEB-04 | الأقسام والتسلسل | `/web-admin/categories ، GET /store/categories` | categories | [#98](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/98) |
| WEB-05 | سلة الحساب والزائر | `/store/cart ، /store/cart/items/{id} ، /store/cart/merge` | cart | [#101](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/101) |
| WEB-06 | العناوين ولقطة الطلب | `/store/me/addresses ، POST /store/checkout/quote` | customer, checkout | [#96](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/96)، [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102)، [#103](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/103) |
| WEB-07 | مراجعة الطلب وأثر المنفذ | `GET /web-admin/orders ، POST /web-admin/orders/{id}/confirm أو /reject` | checkout | [#103](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/103)، [#104](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/104)، [#107](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/107) |
| WEB-08 | الحجز والتحرير والتنفيذ مرة واحدة | `POST /store/orders ، POST /web-admin/orders/{id}/confirm` | journey, checkout, rehearsal | [#103](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/103)، [#104](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/104)، [#107](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/107)، [#115](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/115)، [#116](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/116) |
| WEB-09 | تعريفة وموافقة جديدة | `POST /store/checkout/quote ، POST /store/orders/{id}/accept-quote` | checkout | [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102)، [#104](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/104) |
| WEB-10 | دخول وتسجيل واستعادة وزائر | `/store/auth/* ، GET /store/cart` | customer | [#96](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/96) |
| WEB-11 | المفضلة والملكية | `/store/me/favorites` | favorites | [#101](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/101) |
| WEB-12 | اقتراحات السلة | `GET /store/cart/suggestions` | discovery, cart | [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100)، [#101](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/101) |
| WEB-13 | اختيار العرض الإضافي | `POST /store/checkout/quote` | benefit, checkout | [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102) |
| WEB-14 | سعر موقع مستقل | `GET /store/products ، POST /store/checkout/quote` | discovery, benefit | [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100)، [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102) |
| WEB-15 | أهلية القسيمة والحجز | `POST /store/checkout/quote ، POST /store/orders` | benefit, journey | [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102)، [#103](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/103)، [#115](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/115) |
| WEB-16 | توزيع القسائم واستحقاقاتها | `/coupons/{id}/distributions ، GET /store/me/coupons` | distribution, benefit | [#54](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/54)، [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102) |
| WEB-17 | فترات الحملات | `/web-discounts ، GET /store/products` | discovery, benefit | [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100)، [#102](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/102) |
| WEB-18 | بحث عربي واقتراح | `GET /store/products ، GET /store/suggestions` | discovery | [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100) |
| WEB-19 | ميزانية وفلاتر وترتيب | `GET /store/products` | discovery, report | [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100)، [#114](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/114) |
| WEB-20 | صفحات وقواعد البطاقات | `/web-admin/pages ، GET /store/pages/{slug}` | content | [#113](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/113) |
| WEB-21 | فيديوهات وتوقيت العرض | `/web-admin/videos ، GET /store/videos` | content | [#113](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/113) |
| WEB-22 | تتبع وإرسال وتحصيل | `GET /store/orders/{id}/tracking ، /shipping-orders/{id}/dispatch و/deliver` | checkout, journey | [#108](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/108)، [#115](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/115) |
| WEB-23 | تقييم المتجر والخدمة والتوصيل | `POST /store/orders/{id}/reviews ، GET /store/reviews` | checkout | [#112](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/112) |
| WEB-24 | محفظة وCOD وتسوية | `/store/orders/{id}/payment-proofs ، /web-admin/proofs ، /shipping-settlements` | checkout | [#105](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/105)، [#106](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/106)، [#108](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/108) |
| WEB-25 | فحص ومرتجعات ورد مالي | `/web-admin/orders/{id}/returns ، POST /web-admin/refunds/{id}/pay` | checkout, rehearsal | [#109](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/109)، [#110](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/110)، [#111](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/111)، [#116](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/116) |
| WEB-26 | موظفو الموقع والصلاحيات | `/web-admin/staff ، /web-admin/staff/{id}/permissions` | staff, journey | [#97](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/97)، [#115](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/115) |
| WEB-27 | تواصل Gmail وواتساب | `/store/contact ، /web-admin/settings/branches/{id}/contact` | content | [#113](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/113) |
| WEB-28 | متغيرات المنتج والصور والسعر | `GET /store/products/{slug}` | publish, discovery | [#98](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/98)، [#99](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/99)، [#100](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/100) |
| WEB-29 | مراجعات المنتجات وإخفاؤها | `GET /store/products/{slug}/reviews ، POST /web-admin/reviews/{id}/hide` | checkout | [#112](https://github.com/mohamedeltramsy71-dev/Elmahata_store/pull/112) |

## مفاتيح الاختبارات

| المفتاح | الاختبار |
| --- | --- |
| publish، categories، discovery | [WebCatalogPublishingTests](../../backend/tests/Elmahata.IntegrationTests/WebCatalogPublishingTests.cs) يغطي النشر والصور العامة وعزل الفروع ودورات الأقسام والبحث والأسعار والفلاتر. |
| cart، favorites | [WebCatalogPublishingTests.Cart](../../backend/tests/Elmahata.IntegrationTests/WebCatalogPublishingTests.Cart.cs) يغطي الدمج والتعارض والملكية والمفضلة. |
| customer | [WebCustomerTests](../../backend/tests/Elmahata.IntegrationTests/WebCustomerTests.cs) يغطي التحقق من الهوية واستعادة الجلسة والعناوين. |
| staff | [WebStaffTests](../../backend/tests/Elmahata.IntegrationTests/WebStaffTests.cs) يغطي لوحة الإدارة والأدوار وعزل الفروع. |
| checkout، report | [WebCatalogPublishingTests.Checkout](../../backend/tests/Elmahata.IntegrationTests/WebCatalogPublishingTests.Checkout.cs) يغطي التعريفة والحجز والدفع والشحن والتسوية والمرتجعات والتقييم والتقارير ومطابقة SQL. |
| journey | [WebCatalogPublishingTests.Journey](../../backend/tests/Elmahata.IntegrationTests/WebCatalogPublishingTests.Journey.cs) يغطي شراء البضاعة واعتماد الكوبون ومنع بيع آخر قطعة لدى الكاشير والتنفيذ مرة واحدة. |
| benefit | [WebOrderBenefitsTests](../../backend/tests/Elmahata.IntegrationTests/WebOrderBenefitsTests.cs) يغطي حجز الحصة وإطلاقها والتسعير والمرتجعات وشرائح السلة. |
| distribution | [CouponLifecycleTests](../../backend/tests/Elmahata.IntegrationTests/CouponLifecycleTests.cs) مرجع اختبارات القسائم في المجموعة 6. |
| content | [WebCatalogPublishingTests.Content](../../backend/tests/Elmahata.IntegrationTests/WebCatalogPublishingTests.Content.cs) يغطي الصفحات والفيديوهات وعزل التواصل وإعادة المحاولة. |
| rehearsal | [WebStoreRehearsalTests](../../backend/tests/Elmahata.IntegrationTests/WebStoreRehearsalTests.cs) و[FinanceProtectionTests](../../backend/tests/Elmahata.IntegrationTests/FinanceProtectionTests.cs) يغطيان الاسترجاع ومطابقة SQL وصلاحيات التشغيل. |

## قبل النشر

تنفيذ Angular واختبار الواجهة على المتصفح تسليم منفصل. على الاستضافة تُكرر تجربة الاسترجاع والمطابقة بحسابات التشغيل الفعلية، وتُختبر جلسات HTTPS وGoogle ومزودا الإثبات والتواصل ومفاتيح Data Protection وعامل انتهاء الحجوزات. راجع [دليل التجربة](../deploy/WEB-REHEARSAL.md).
