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

    public static Error TooManyLines { get; } = Error.Validation("الطلب بيقبل من بند لحد 500 بند.");

    public static Error DuplicateLine { get; } = Error.Validation("الصنف اتكرر في نفس الطلب.");

    public static Error InvalidLine { get; } = Error.Validation(
        "بيانات البند غير صحيحة: الكمية من صفر لحد مليون والسبب لحد 300 حرف.");

    public static Error LineNotInCount { get; } = Error.NotFound("فيه صنف مش موجود في بنود الجرد ده.");

    public static Error SerialsNotAllowed { get; } = Error.Validation(
        "الأرقام التسلسلية للأصناف اللي بالسيريال بس.");

    public static Error TrackedNeedsSerials { get; } = Error.Validation(
        "الصنف بالسيريال بيتعد بمسح قطعه، ولو كمية مكتوبة لازم تساوي عدد المسوح.");

    public static Error QuantityRequired { get; } = Error.Validation("الكمية المعدودة مطلوبة.");

    public static Error SerialNotFound(string serial) =>
        Error.NotFound($"السيريال {serial} مش موجود في الفرع ده.");

    public static Error SerialNotInCount(string serial) => Error.Conflict(
        $"السيريال {serial} مش من قطع الصنف ده في المكان المجرود، أو مش في المخزون.",
        ErrorCodes.SerialNotInCount);

    public static Error Incomplete(int remaining) => Error.Conflict(
        $"لسه {remaining} بند ما اتعدّش، والصفر لازم يتكتب صراحة.",
        ErrorCodes.CountIncomplete);

    public static Error ReasonRequired(int missing) => Error.Validation(
        $"فيه {missing} بند فيه فرق من غير سبب.",
        ErrorCodes.ReasonRequired);

    public static Error StockChanged { get; } = Error.Conflict(
        "الرصيد اتغيّر بعد بدء الجرد، ألغِ الجلسة وابدأ جرد جديد.",
        ErrorCodes.StockChangedDuringCount);

    public static Error BelowReserved { get; } = Error.Conflict(
        "فيه صنف معدود أقل من المحجوز له، ألغِ الجرد وفُكّ الحجز وابدأ من جديد.",
        ErrorCodes.CountBelowReserved);

    public static Error NotSignedIn { get; } = Error.Unauthorized("لازم تسجل دخول.");
}
