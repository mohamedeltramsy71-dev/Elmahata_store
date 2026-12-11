using Elmahata.Application.Common;

namespace Elmahata.Application.Purchasing;

public static class PurchaseReturnErrors
{
    public static readonly Error NotFound =
        Error.NotFound("مرتجع الشراء غير موجود.", ErrorCodes.NotFound);

    public static readonly Error InvoiceNotFound =
        Error.NotFound("فاتورة الشراء غير موجودة.", ErrorCodes.NotFound);

    public static readonly Error InvoiceCancelled =
        Error.Conflict("لا يمكن عمل مرتجع على فاتورة شراء ملغاة.", ErrorCodes.PurchaseReturnInvoiceCancelled);

    public static readonly Error ReasonRequired =
        Error.Validation("سبب المرتجع مطلوب.", ErrorCodes.ReasonRequired);

    public static readonly Error NoLines =
        Error.Validation("يجب أن يحتوي المرتجع على صنف واحد على الأقل.");

    public static readonly Error DuplicateLine =
        Error.Validation("لا يمكن تكرار نفس سطر الفاتورة في نفس المرتجع.");

    public static readonly Error LineNotFound =
        Error.NotFound("أحد بنود فاتورة الشراء غير موجود في هذه الفاتورة.", ErrorCodes.NotFound);

    public static readonly Error QuantityExceeded =
        Error.Conflict("الكمية المطلوب إرجاعها تتجاوز الكمية المتبقية القابلة للإرجاع.", ErrorCodes.PurchaseReturnQuantityExceeded);

    public static readonly Error SerialUnitsRequired =
        Error.Validation("الأصناف المتتبّعة بالسيريال تتطلب تحديد الأجهزة المرجعة بعدد مطابق للكمية بدون تكرار.");

    public static readonly Error SerialUnitsNotAllowed =
        Error.Validation("لا يمكن تحديد أجهزة بسيريال لصنف غير متتبّع بالسيريال.");

    public static readonly Error UnitUnavailable =
        Error.Conflict("أحد الأجهزة المحددة غير تابع لهذا البند أو لم يعد متاحاً في مخزون الفرع.", ErrorCodes.PurchaseReturnUnitUnavailable);

    public static readonly Error RefundExceedsTotal =
        Error.Validation("مبلغ الاسترداد النقدي لا يمكن أن يتجاوز إجمالي المرتجع.", ErrorCodes.PurchaseReturnRefundExceedsTotal);

    public static readonly Error PaymentMethodRequired =
        Error.Validation("طريقة الدفع مطلوبة عند تسجيل استرداد نقدي مع المرتجع.", ErrorCodes.PaymentMethodRequired);
}