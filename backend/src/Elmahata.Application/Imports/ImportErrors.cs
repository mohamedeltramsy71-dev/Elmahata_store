using Elmahata.Application.Common;

namespace Elmahata.Application.Imports;

internal static class ImportErrors
{
    public static Error NoUser => Error.Unauthorized("لازم تسجّل الدخول الأول.");

    public static Error NotFound => Error.NotFound("الاستيراد ده مش موجود.");

    public static Error TooLarge => Error.Validation(
        $"حجم الملف أكبر من {ImportLimits.MaxFileBytes / (1024 * 1024)} ميجا.",
        ErrorCodes.FileTooLarge);

    public static Error AlreadyApplied => Error.Conflict(
        "الملف ده اتعتمد قبل كده على نفس الفرع.",
        ErrorCodes.ImportAlreadyApplied);

    public static Error File(FileProblem problem) => Error.Validation(problem.Message, problem.Code);
}
