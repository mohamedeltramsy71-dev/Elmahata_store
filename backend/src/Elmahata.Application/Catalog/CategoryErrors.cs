using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

public static class CategoryErrors
{
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error NotFound { get; } = Error.NotFound("الفئة غير موجودة.");

    public static Error NameTaken { get; } = Error.Conflict(
        "توجد فئة أخرى بهذا الاسم في نفس المستوى.",
        ErrorCodes.CategoryNameTaken);

    public static Error HasChildren { get; } = Error.Conflict(
        "لا يمكن حذف فئة تحتها أقسام فرعية.",
        ErrorCodes.CategoryHasChildren);

    public static Error HasProducts { get; } = Error.Conflict(
        "لا يمكن حذف فئة عليها منتجات.",
        ErrorCodes.CategoryHasProducts);

    public static Error ParentNotFound { get; } = Parent("الفئة الأب غير موجودة.");

    public static Error Cycle { get; } = Parent("لا يمكن نقل الفئة تحت نفسها أو تحت أحد أقسامها.");

    public static Error TooDeep { get; } = Parent("أقصى عمق للأقسام 3 مستويات.");

    private static Error Parent(string message) =>
        Error.ValidationFields(
            new Dictionary<string, string[]> { ["parentId"] = [message] },
            InvalidRequest);
}
