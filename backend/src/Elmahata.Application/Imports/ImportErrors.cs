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

    public static Error NotPreviewed => Error.Conflict(
        "الاستيراد ده مش في حالة المعاينة، فمينفعش يتعتمد.",
        ErrorCodes.ImportNotPreviewed);

    public static Error HasErrors => Error.Validation(
        "الملف فيه أخطاء، صلّحها وارفعه تاني.",
        ErrorCodes.ImportHasErrors);

    public static Error HasMissing => Error.Validation(
        "الملف فيه فئات أو ماركات أو خصائص مش موجودة. اعتمده مع createMissing=true أو أضفها الأول.",
        ErrorCodes.ImportHasMissing);

    public static Error Changed(string detail) => Error.Conflict(
        "الكتالوج اتغيّر بعد المعاينة: " + detail + " ارفع الملف وعاينه تاني.",
        ErrorCodes.ImportChanged);

    public static Error File(FileProblem problem) => Error.Validation(problem.Message, problem.Code);
}
