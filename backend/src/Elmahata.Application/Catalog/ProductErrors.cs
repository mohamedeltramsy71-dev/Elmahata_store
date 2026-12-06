using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

public static class ProductErrors
{
    public static Error NotFound { get; } = Error.NotFound("المنتج غير موجود.");

    public static Error VariantNotFound { get; } = Error.NotFound("المتغير غير موجود.");

    public static Error CategoryUnavailable { get; } =
        Error.Validation("الفئة غير موجودة أو غير مفعلة.");

    public static Error BrandUnavailable { get; } =
        Error.Validation("الماركة غير موجودة أو غير مفعلة.");

    public static Error TooManyAttributes { get; } =
        Error.Validation("الحد الأقصى ست خصائص للمنتج.");

    public static Error DuplicateAttributes { get; } =
        Error.Validation("لا تكرر نفس الخاصية.");

    public static Error AttributeUnavailable { get; } =
        Error.Validation("إحدى الخصائص غير موجودة أو غير مفعلة.");

    public static Error ValuesMismatch { get; } =
        Error.Validation("اختر قيمة واحدة لكل خاصية من خصائص المنتج.");

    public static Error ValueUnavailable { get; } =
        Error.Validation("إحدى القيم غير موجودة أو غير مفعلة.");

    public static Error MinPriceAboveSalePrice { get; } =
        Error.Validation("الحد الأدنى للبيع لا يزيد عن سعر البيع.");

    public static Error NameTooLong { get; } =
        Error.Validation("اسم المتغير مع قيمه يزيد عن 300 حرف.");

    public static Error PriceChangeForbidden { get; } =
        Error.Forbidden("ليس لديك صلاحية تحديد أو تعديل سعر البيع والحد الأدنى.");

    public static Error DuplicateVariant { get; } = Error.Conflict(
        "يوجد متغير آخر بنفس القيم في هذا المنتج.",
        ErrorCodes.VariantAlreadyExists);

    public static Error HasManyVariants { get; } = Error.Conflict(
        "لا تتغير خصائص المنتج بعد أن يصير له أكثر من متغير.",
        ErrorCodes.ProductHasManyVariants);

    public static Error HasNoOptions { get; } = Error.Conflict(
        "المنتج بلا خصائص، أضف له خصائص أولاً لتضيف متغيراً.",
        ErrorCodes.ProductHasNoOptions);

    public static Error SerialTrackingLocked { get; } = Error.Conflict(
        "لا يتغير تتبع الرقم التسلسلي بعد أن تحرك مخزون المنتج.",
        ErrorCodes.SerialTrackingLocked);
}
