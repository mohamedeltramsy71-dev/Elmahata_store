using Elmahata.Application.Common;

namespace Elmahata.Application.Stock;

public static class StockErrors
{
    public static Error BranchNotFound { get; } = Error.NotFound("الفرع غير موجود.");

    public static Error VariantNotFound { get; } = Error.NotFound("الصنف غير موجود.");

    public static Error NoBranch { get; } = Error.Forbidden("حسابك غير مرتبط بفرع.");

    public static Error OtherBranch { get; } = Error.Forbidden("ليس لديك صلاحية على مخزون فرع آخر.");

    public static Error NoLines { get; } = Error.Validation("لازم يكون فيه صنف واحد على الأقل.");

    public static Error InvalidQuantity { get; } = Error.Validation(
        "الكمية لازم تكون أكبر من صفر وفي حدود المسموح.");

    public static Error InvalidCost { get; } = Error.Validation("التكلفة لازم تكون صفر أو أكتر وفي حدود المسموح.");

    public static Error CostRequired { get; } = Error.Validation("تكلفة الوحدة مطلوبة لهذه الحركة.");

    public static Error InvalidType { get; } = Error.Validation("نوع الحركة غير صحيح.");

    public static Error InvalidLocation { get; } = Error.Validation("مكان المخزون غير صحيح.");

    public static Error SameLocation { get; } = Error.Validation("النقل لازم يكون بين البضاعة والمخزون.");

    public static Error InsufficientStock { get; } = Error.Conflict(
        "الكمية المتاحة لا تكفي.",
        ErrorCodes.InsufficientStock);

    public static Error Frozen { get; } = Error.Conflict(
        "الصنف داخل جرد مفتوح، ولا يتحرك حتى يُغلق الجرد.",
        ErrorCodes.StockFrozen);

    public static Error SerialTracked { get; } = Error.Conflict(
        "الصنف ده بالسيريال، كميته بتتغير بتسجيل الأجهزة نفسها مش بحركة كمية.",
        ErrorCodes.SerialTracked);

    public static Error NotEnoughReserved { get; } = Error.Conflict(
        "الكمية المحجوزة أقل من المطلوب فكها.",
        ErrorCodes.NotEnoughReserved);
}
