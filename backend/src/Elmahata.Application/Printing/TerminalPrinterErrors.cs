using Elmahata.Application.Common;
using Elmahata.Application.Terminals;

namespace Elmahata.Application.Printing;

public static class TerminalPrinterErrors
{
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static Error TerminalNotFound => TerminalErrors.NotFound;

    public static Error TerminalInactive { get; } = Error.Conflict(
        "الجهاز موقوف، فلا يمكن تغيير طابعاته.",
        ErrorCodes.TerminalInactive);

    public static Error NoPrinter { get; } = Error.NotFound("لا توجد طابعة لهذا النوع على هذا الجهاز.");

    public static Error KindInvalid { get; } = Error.ValidationFields(
        new Dictionary<string, string[]> { ["kind"] = [ValidationMessages.EnumValue] },
        InvalidRequest);

    public static Error ProfileUnavailable { get; } = Error.ValidationFields(
        new Dictionary<string, string[]>
        {
            ["printProfileId"] = ["القالب غير موجود، أو موقوف، أو لا يناسب هذا النوع أو فرع الجهاز."],
        },
        InvalidRequest);
}
