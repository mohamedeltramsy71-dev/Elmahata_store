using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

public static class ProductCodeErrors
{
    public static Error NotFound { get; } = Error.NotFound("الكود غير موجود.");

    public static Error LookupNotFound { get; } = Error.NotFound("لا يوجد منتج بهذا الكود.");

    public static Error InvalidType { get; } = Error.Validation("نوع الكود غير صحيح.");

    public static Error Taken { get; } = Error.Conflict(
        "هذا الكود مسجل بالفعل، ولا يتكرر كود قديم حتى لو عُطّل.",
        ErrorCodes.ProductCodeTaken);
}
