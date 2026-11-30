using System.Text.Json;
using Elmahata.API.Common;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Elmahata.API.Errors;

/// <summary>The answer to a request that fails validation before reaching its action.</summary>
internal static class ValidationResponses
{
    private const string WholeRequest = "request";
    private const string InvalidValue = "قيمة غير صالحة.";
    private const string InvalidRequest = "البيانات المرسلة غير صحيحة.";

    public static IActionResult Create(ActionContext context)
    {
        var errors = context.ModelState
            .SelectMany(entry => entry.Value?.Errors.Select(error => (Field: FieldName(entry.Key), error))
                ?? [])
            .GroupBy(item => item.Field, item => UserMessage(item.error), StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);

        return Error.ValidationFields(errors, InvalidRequest).ToResponse();
    }

    // "UserName" and "$.userName" are both reported as "userName".
    private static string FieldName(string key)
    {
        var path = key.TrimStart('$', '.');

        return path.Length == 0
            ? WholeRequest
            : string.Join('.', path.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
    }

    // Only messages written for the user are passed on. The framework's own messages are
    // in English and can name internal types.
    private static string UserMessage(ModelError error) =>
        error.ErrorMessage.Any(character => character is >= '\u0600' and <= '\u06FF')
            ? error.ErrorMessage
            : InvalidValue;
}
