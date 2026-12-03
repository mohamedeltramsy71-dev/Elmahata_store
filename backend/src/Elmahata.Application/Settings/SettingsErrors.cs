using Elmahata.Application.Common;

namespace Elmahata.Application.Settings;

public static class SettingsErrors
{
    public const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error BranchUnavailable { get; } = Error.ValidationFields(
        new Dictionary<string, string[]> { ["branchId"] = ["الفرع غير موجود."] },
        InvalidRequest);

    public static Error Invalid(IReadOnlyDictionary<string, string[]> fields) =>
        Error.ValidationFields(fields, InvalidRequest);
}
