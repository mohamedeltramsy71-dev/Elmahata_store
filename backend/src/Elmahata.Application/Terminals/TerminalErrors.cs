using Elmahata.Application.Common;

namespace Elmahata.Application.Terminals;

public static class TerminalErrors
{
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error NotFound { get; } = Error.NotFound("الجهاز غير موجود.");

    public static Error MachineKeyTaken { get; } = Error.Conflict(
        "هذا الجهاز مسجل بالفعل.",
        ErrorCodes.MachineKeyTaken);

    public static Error HasOpenShift { get; } = Error.Conflict(
        "لا يمكن إيقاف جهاز عليه وردية مفتوحة.",
        ErrorCodes.TerminalHasOpenShift);

    public static Error BranchUnavailable { get; } = Error.ValidationFields(
        new Dictionary<string, string[]> { ["branchId"] = ["الفرع غير موجود أو موقوف."] },
        InvalidRequest);
}
