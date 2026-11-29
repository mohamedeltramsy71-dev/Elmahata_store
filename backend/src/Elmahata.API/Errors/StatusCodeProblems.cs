using Elmahata.Application.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace Elmahata.API.Errors;

/// <summary>Gives a body to error responses that were produced without one.</summary>
internal static class StatusCodeProblems
{
    public static Task WriteAsync(StatusCodeContext context)
    {
        var status = context.HttpContext.Response.StatusCode;
        var (code, message) = Describe(status);

        return ApiProblem.WriteAsync(context.HttpContext, status, code, message);
    }

    private static (string Code, string Message) Describe(int status) => status switch
    {
        StatusCodes.Status401Unauthorized => (ErrorCodes.Unauthorized, "يجب تسجيل الدخول."),
        StatusCodes.Status403Forbidden => (ErrorCodes.Forbidden, "ليس لديك صلاحية لتنفيذ هذا الإجراء."),
        StatusCodes.Status404NotFound => (ErrorCodes.NotFound, "العنصر المطلوب غير موجود."),
        StatusCodes.Status405MethodNotAllowed => (ErrorCodes.MethodNotAllowed, "هذه العملية غير مسموحة."),
        StatusCodes.Status415UnsupportedMediaType => (ErrorCodes.UnsupportedMediaType, "صيغة الطلب غير مدعومة."),
        >= StatusCodes.Status500InternalServerError => (ErrorCodes.InternalError, "حدث خطأ غير متوقع. حاول مرة أخرى."),
        _ => (ErrorCodes.BadRequest, "تعذّر تنفيذ الطلب."),
    };
}
