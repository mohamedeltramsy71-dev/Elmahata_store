using Elmahata.Application.Common;

namespace Elmahata.Application.Purchasing;

public static class SupplierPaymentErrors
{
    public static readonly Error NotFound =
        Error.NotFound("سند الدفع غير موجود.", ErrorCodes.NotFound);

    public static readonly Error InvalidAmount =
        Error.Validation("مبلغ الدفعة يجب أن يكون أكبر من صفر.");

    public static readonly Error AlreadyVoided =
        Error.Conflict("سند الدفع مُبطل بالفعل.", ErrorCodes.SupplierPaymentAlreadyVoided);

    public static readonly Error VoidReasonRequired =
        Error.Validation("سبب إبطال الدفعة مطلوب.", ErrorCodes.ReasonRequired);
}