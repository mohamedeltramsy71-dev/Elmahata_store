using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

public static class BrandErrors
{
    public static Error NotFound { get; } = Error.NotFound("الماركة غير موجودة.");

    public static Error NameTaken { get; } = Error.Conflict(
        "توجد ماركة أخرى بهذا الاسم.",
        ErrorCodes.BrandNameTaken);

    public static Error InUse { get; } = Error.Conflict(
        "لا يمكن حذف ماركة عليها منتجات، يمكنك تعطيلها.",
        ErrorCodes.BrandInUse);
}
