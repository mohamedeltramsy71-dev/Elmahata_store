using Elmahata.Application.Common;

namespace Elmahata.Application.Stock;

public static class StockCountErrors
{
    public static Error NotFound { get; } = Error.NotFound("جلسة الجرد غير موجودة.");

    public static Error AlreadyOpen { get; } = Error.Conflict(
        "فيه جرد مفتوح لنفس الفرع والمكان، اعتمده أو ألغيه الأول.",
        ErrorCodes.CountAlreadyOpen);

    public static Error NotOpen { get; } = Error.Conflict(
        "جلسة الجرد دي مش مفتوحة.",
        ErrorCodes.CountNotOpen);

    public static Error InvalidScope { get; } = Error.Validation("نطاق الجرد غير صحيح.");

    public static Error ScopeMismatch { get; } = Error.Validation(
        "بيانات النطاق مش مطابقة لنوعه: الكامل من غير فئة أو أصناف، والفئة بفئة فقط، والمختار بأصناف فقط.");

    public static Error TooManyVariants { get; } = Error.Validation(
        "الجرد المختار بيقبل من صنف واحد لحد 500 صنف.");

    public static Error CategoryNotFound { get; } = Error.NotFound("الفئة غير موجودة.");

    public static Error EmptyScope { get; } = Error.Validation("مفيش أصناف في النطاق ده تتجرد.");

    public static Error NotesTooLong { get; } = Error.Validation("الملاحظات أطول من 500 حرف.");

    public static Error NotSignedIn { get; } = Error.Unauthorized("لازم تسجل دخول.");
}
