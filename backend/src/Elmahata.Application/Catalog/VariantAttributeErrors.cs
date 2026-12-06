using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

public static class VariantAttributeErrors
{
    public static Error NotFound { get; } = Error.NotFound("الخاصية غير موجودة.");

    public static Error ValueNotFound { get; } = Error.NotFound("القيمة غير موجودة.");

    public static Error NameTaken { get; } = Error.Conflict(
        "توجد خاصية أخرى بهذا الاسم.",
        ErrorCodes.VariantAttributeNameTaken);

    public static Error ValueTaken { get; } = Error.Conflict(
        "هذه القيمة موجودة في الخاصية.",
        ErrorCodes.VariantAttributeValueTaken);
}
