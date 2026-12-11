using Elmahata.Application.Common;

namespace Elmahata.Application.Payments;

public static class PaymentMethodErrors
{
    public static readonly Error NotFound =
        Error.NotFound("طريقة الدفع غير موجودة.", ErrorCodes.NotFound);

    public static readonly Error NameTaken =
        Error.Conflict("يوجد طريقة دفع بهذا الاسم بالفعل.", ErrorCodes.PaymentMethodNameTaken);

    public static readonly Error SystemLocked =
        Error.Conflict("لا يمكن تعطيل طريقة الدفع النظامية أو تغيير اسمها أو نوعها.", ErrorCodes.SystemPaymentMethodLocked);
}