using Elmahata.Application.Common;


namespace Elmahata.Application.Branches;

public static class BranchErrors
{
    public static Error NotFound { get; } = Error.NotFound("الفرع غير موجود.");

    public static Error NameTaken { get; } = Error.Conflict(
        "يوجد فرع آخر بهذا الاسم.",
        ErrorCodes.BranchNameTaken);

    public static Error MainBranchProtected { get; } = Error.Conflict(
        "الفرع الرئيسي لا يمكن إيقافه.",
        ErrorCodes.MainBranchProtected);

    public static Error HasActiveUsers { get; } = Error.Conflict(
        "لا يمكن إيقاف فرع عليه موظفون مفعّلون.",
        ErrorCodes.BranchHasActiveUsers);

    public static Error HasOpenShift { get; } = Error.Conflict(
        "لا يمكن إيقاف فرع عليه وردية مفتوحة.",
        ErrorCodes.BranchHasOpenShift);
}
