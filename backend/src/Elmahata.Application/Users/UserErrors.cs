using Elmahata.Application.Common;

namespace Elmahata.Application.Users;

public static class UserErrors
{
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error NotFound { get; } = Error.NotFound("الموظف غير موجود.");

    public static Error UserNameTaken { get; } = Error.Conflict(
        "اسم المستخدم مستخدم بالفعل.",
        ErrorCodes.UserNameTaken);

    public static Error EmailTaken { get; } = Error.Conflict(
        "البريد الإلكتروني مستخدم بالفعل.",
        ErrorCodes.EmailTaken);

    public static Error OwnerProtected { get; } = Error.Conflict(
        "لا يمكن تنفيذ هذه العملية على حساب صاحب المحل.",
        ErrorCodes.OwnerProtected);

    public static Error CannotDeactivateSelf { get; } = Error.Conflict(
        "لا يمكنك إيقاف حسابك.",
        ErrorCodes.CannotDeactivateSelf);

    public static Error HasOpenShift { get; } = Error.Conflict(
        "على الموظف وردية مفتوحة. أغلقها أولاً.",
        ErrorCodes.UserHasOpenShift);

    public static Error UserTypeNotAllowed { get; } = Field(
        "userType",
        "اختر موظف محل أو موظف موقع.");

    public static Error BranchNotAllowed { get; } = Field("branchId", "موظف الموقع لا يرتبط بفرع.");

    public static Error BranchUnavailable { get; } = Field("branchId", "الفرع غير موجود أو موقوف.");

    public static Error InvalidRoles { get; } = Field(
        "roleIds",
        "اختر أدواراً موجودة تناسب نوع الموظف. دور صاحب المحل لا يُسند للموظفين.");

    public static Error InvalidPermission { get; } = Field(
        "permissions",
        "توجد صلاحية غير معروفة أو لا تناسب نوع الموظف.");

    public static Error OwnerOnlyPermission { get; } = Field(
        "permissions",
        "توجد صلاحية خاصة بصاحب المحل ولا تُمنح للموظفين.");

    public static Error RepeatedPermission { get; } = Field(
        "permissions",
        "توجد صلاحية مكررة.");

    private static Error Field(string name, string message) =>
        Error.ValidationFields(
            new Dictionary<string, string[]> { [name] = [message] },
            InvalidRequest);
}
