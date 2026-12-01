using Elmahata.Application.Common;

namespace Elmahata.Application.Shifts;

public static class ShiftErrors
{
    public static Error NotFound { get; } = Error.NotFound("الوردية غير موجودة.");

    public static Error NoOpenShift { get; } = Error.NotFound("لا توجد وردية مفتوحة.");

    public static Error CashierDisabled { get; } = Error.Forbidden(
        "الحساب موقوف.",
        ErrorCodes.AccountDisabled);

    public static Error TerminalInactive { get; } = Error.Conflict(
        "الجهاز موقوف.",
        ErrorCodes.TerminalInactive);

    public static Error BranchInactive { get; } = Error.Conflict(
        "الفرع موقوف.",
        ErrorCodes.BranchInactive);

    public static Error AlreadyOpen { get; } = Error.Conflict(
        "لديك وردية مفتوحة بالفعل.",
        ErrorCodes.ShiftAlreadyOpen);

    public static Error TerminalBusy { get; } = Error.Conflict(
        "على هذا الجهاز وردية مفتوحة لموظف آخر.",
        ErrorCodes.TerminalBusy);

    public static Error AlreadyClosed { get; } = Error.Conflict(
        "الوردية مغلقة بالفعل.",
        ErrorCodes.ShiftAlreadyClosed);

    // The message does not tell the expected amount, nor how far the count is from it.
    public static Error CloseNoteRequired { get; } = Error.Conflict(
        "يوجد فرق في الدرج. راجع العد، ثم اكتب ملاحظة لإغلاق الوردية.",
        ErrorCodes.CloseNoteRequired);
}
