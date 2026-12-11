using Elmahata.Application.Common;

namespace Elmahata.Application.Purchasing;

public static class PurchaseInvoiceErrors
{
    public static readonly Error NotFound =
        Error.NotFound("فاتورة الشراء غير موجودة.", ErrorCodes.NotFound);

    public static readonly Error SupplierNotFound =
        Error.NotFound("المورد غير موجود.", ErrorCodes.NotFound);

    public static readonly Error SupplierInactive =
        Error.Conflict("المورد غير نشط ولا يمكن تسجيل فاتورة شراء عليه.", ErrorCodes.SupplierInactive);

    public static readonly Error PaymentMethodNotFound =
        Error.NotFound("طريقة الدفع غير موجودة.", ErrorCodes.NotFound);

    public static readonly Error PaymentMethodInactive =
        Error.Conflict("طريقة الدفع غير نشطة.", ErrorCodes.PaymentMethodInactive);

    public static readonly Error PaymentMethodRequired =
        Error.Validation("طريقة الدفع مطلوبة عند سداد مبلغ مع الفاتورة.", ErrorCodes.PaymentMethodRequired);

    public static readonly Error PaidExceedsTotal =
        Error.Validation("المبلغ المدفوع عند الإنشاء لا يمكن أن يتجاوز إجمالي الفاتورة.", ErrorCodes.PurchasePaidExceedsTotal);

    public static readonly Error ShiftNotFound =
        Error.NotFound("الوردية غير موجودة في هذا الفرع.", ErrorCodes.NotFound);

    public static readonly Error ShiftClosed =
        Error.Conflict("الوردية مغلقة ولا يمكن ربط الدفعة بها.", ErrorCodes.ShiftAlreadyClosed);

    public static readonly Error NoLines =
        Error.Validation("يجب أن تحتوي الفاتورة على صنف واحد على الأقل.");

    public static readonly Error InvalidLineCost =
        Error.Validation("تكلفة الوحدة يجب أن تكون أكبر من صفر.");

    public static readonly Error InvalidSalePrice =
        Error.Validation("سعر البيع يجب أن يكون أكبر من أو يساوي الحد الأدنى للبيع.");

    public static readonly Error SerialUnitsRequired =
        Error.Validation("الأصناف المتتبّعة بالسيريال تتطلب إدخال بيانات الأجهزة بعدد مطابق للكمية.");

    public static readonly Error SerialUnitsNotAllowed =
        Error.Validation("لا يمكن إدخال سيريالات لصنف غير متتبّع بالسيريال.");

    public static readonly Error AlreadyCancelled =
        Error.Conflict("فاتورة الشراء ملغاة بالفعل.", ErrorCodes.PurchaseInvoiceAlreadyCancelled);

    public static readonly Error HasReturns =
        Error.Conflict("لا يمكن إلغاء فاتورة شراء بعد تسجيل مرتجعات عليها.", ErrorCodes.PurchaseInvoiceHasReturns);

    public static readonly Error UnitUnavailable =
        Error.Conflict("لا يمكن إلغاء الفاتورة لأن أحد الأجهزة المسجلة بالسيريال لم يعد متاحاً في مخزون الفرع.", ErrorCodes.PurchaseInvoiceUnitUnavailable);

    public static readonly Error CancelReasonRequired =
        Error.Validation("سبب الإلغاء مطلوب.", ErrorCodes.ReasonRequired);
}