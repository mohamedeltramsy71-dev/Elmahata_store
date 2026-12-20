# تسليم المجموعة ٨ للديسكتوب

[خطة التنفيذ](PLAN-08-Service-Providers.md) · [تصميم البيانات](../erd/ERD-08-Service-Providers.md) · [دليل التشغيل](../deploy/RUNBOOK.md#المجموعة-٨--مراجعة-شركات-الخدمات)

كل المسارات تبدأ بـ `/api/v1`. تتبع الشركة والماكينة الفرع. المستخدم محدود الفروع يعمل داخل فرعه. المالك يحدد `branchId` عند الحاجة. لإظهار السجلات الموقوفة في القوائم استخدم `includeInactive=true`.

| الإجراء | المسار | الصلاحية |
| --- | --- | --- |
| عرض الدليل | `GET /service-providers`، `GET /service-providers/{id}`، `GET /service-providers/{id}/machines`، `GET /service-machines/{id}` | `ServiceProviders.View` |
| إنشاء شركة أو تسجيل ماكينة | `POST /service-providers`، `POST /service-providers/{id}/machines` | `ServiceProviders.Create` |
| تعديل الاسم | `PUT /service-providers/{id}`، `PUT /service-machines/{id}` | `ServiceProviders.Update` |
| إيقاف | `POST /service-providers/{id}/disable`، `POST /service-machines/{id}/retire` | `ServiceProviders.Delete` |
| تصحيح الافتتاح | `POST /service-machines/{id}/opening-balance/correct` | `ServiceProviders.Correct` |
| كشف التوريدات ومعاينة اليوم | `GET /service-machines/{id}/top-ups?date=YYYY-MM-DD`، `GET /service-machines/{id}/days/{date}` | `ServiceProviders.View` |
| تسجيل توريد | `POST /service-machines/{id}/top-ups` | `ServiceProviders.TopUp` |
| عكس قبل الإقفال | `POST /service-machines/{id}/top-ups/{topUpId}/reverse` | `ServiceProviders.Correct` |
| إقفال يوم | `POST /service-machines/{id}/days/{date}/close` | `ServiceProviders.CloseDay` |
| تصحيح يوم | `POST /service-machines/{id}/days/{date}/corrections` | `ServiceProviders.Correct` |
| التقرير | `GET /reports/service-providers` | `Reports.ServiceProviders` |
| التصدير أو الطباعة | `GET /reports/service-providers/export/xlsx`، `/export/pdf`، `/print` تحت مسار التقرير | صلاحية التقرير مع `Reports.Export` أو `Reports.Print` |

## تشغيل الماكينة

1. سجّل `code` و`displayName` و`initialBalance` الفعلي. يحدد الخادم `startDate` وفق يوم عمل القاهرة. تصحيح الافتتاح متاح قبل أول عملية. للإيقاف أرسل `retiredOn` و`reason` بعد إقفال كل الأيام حتى تاريخ الإيقاف على رصيد نهائي صفر. إيقاف الشركة يتطلب إيقاف ماكيناتها.
2. اعرض `firstMissingDate` وأرصدة المعاينة. حالة `AwaitingPriorClose` تعني إن الافتتاح والمتاح غير معروفين. `Open` يسمح بالإقفال بعد استكمال الأيام السابقة، و`Closed` يعرض آخر إصدار. الصفر يظل قراءة صالحة، وتظل القيم غير المعروفة فارغة.
3. أرسل `rowVersion` مع الكتابة التي تستهدف سجلًا قائمًا. استخدم `machineVersion` من معاينة اليوم أو نتيجة تصحيحه بوصفه قيمة `rowVersion`. يستخدم دليل الماكينات وكشف التوريدات ونتيجة التوريد الاسم `rowVersion`. النسخة قيمة Base64.
4. أنشئ UUID في `operationId` و`Idempotency-Key` لكل طلب توريد أو عكس أو إقفال أو تصحيح. عند انقطاع الاتصال أعد المحاولة بمحتواها ومفاتيحها الأصلية. عند تعارض النسخة اعرض المعاينة الجديدة واطلب التأكيد ثم أنشئ محاولة جديدة. عند `service_operation_id_used` راجع الكشف، و`422` تشير إلى استخدام المفتاح مع طلب مختلف.
5. للإقفال أرسل `closingBalance` أو أكد `noMovement: true`. التصحيح يجمع حسب الحاجة `originalTopUpId` و`newTopUpAmount` و`closingBalance` مع `reason`. اعرض الإصدارات المتأثرة في `closures` ومنها اليوم التالي إذا تغير افتتاحه. المقبوض الفعلي يُسجّل يدويًا في المالية.

## التقارير

- اختر `period` بقيمة `Day` أو `Week` أو `Month` أو `Year` مع `periodDate` عند الحاجة، أو اختر فترة مخصصة عبر `from` و`to`. تشمل الفلاتر `branchId` و`providerId` و`machineId` و`status`. يُتاح `allBranches=true` لصاحب صلاحية كل الفروع، ويعرض ملخص كل فرع على حدة.
- استخدم `page` للأيام و`historyPage` للسجل مع `pageSize`. فلتر الحالة يضيّق التفاصيل مع بقاء المجاميع مبنية على أيام التشغيل في الفترة حتى يوم العمل الحالي. اعرض `confirmedConsumption` وعدد الأيام المقفلة والمطلوبة، واترك `totalConsumption` فارغًا إذا كانت الإقفالات ناقصة.
- أرسل إلى التصدير والطباعة نفس فلاتر الفترة والنطاق والحالة. يتضمن الملف كامل النطاق المقبول بدل الصفحة الحالية. عند `service_report_limit` اطلب تضييق الفترة أو الفلاتر. مسار `/print` يرجع PDF للعرض المباشر.

عقود الموقع للمجموعة ٩ محفوظة في [تسليم الشحن](GROUP-07-WEB-SHIPPING-HANDOFF.md) و[عقد التسعير والحجز](GROUP-06-WEB-ORDER-BENEFITS.md).
