using Elmahata.Application.Common;

namespace Elmahata.Application.Roles;

public static class RoleErrors
{
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error NotFound { get; } = Error.NotFound("الدور غير موجود.");

    public static Error NameTaken { get; } = Error.Conflict(
        "يوجد دور آخر بهذا الاسم.",
        ErrorCodes.RoleNameTaken);

    public static Error SystemRoleLocked { get; } = Error.Conflict(
        "دور النظام لا يمكن تغيير اسمه أو حذفه.",
        ErrorCodes.SystemRoleLocked);

    public static Error InUse { get; } = Error.Conflict(
        "لا يمكن حذف دور مسند لموظفين.",
        ErrorCodes.RoleInUse);

    public static Error ReservedName { get; } = Field("name", "هذا الاسم محجوز لصاحب المحل.");

    public static Error InvalidScope { get; } = Field("scope", "اختر تطبيق الكاشير أو الموقع.");

    public static Error InvalidPermission { get; } = Field(
        "permissions",
        "توجد صلاحية غير معروفة أو لا تناسب نطاق الدور.");

    public static Error OwnerOnlyPermission { get; } = Field(
        "permissions",
        "توجد صلاحية خاصة بصاحب المحل ولا تُضاف للأدوار.");

    public static Error RepeatedPermission { get; } = Field("permissions", "توجد صلاحية مكررة.");

    private static Error Field(string name, string message) =>
        Error.ValidationFields(
            new Dictionary<string, string[]> { [name] = [message] },
            InvalidRequest);
}
