namespace Elmahata.Application.Common;

/// <summary>Describes an expected failure.</summary>
public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null)
{
    public static Error Validation(string message, string code = ErrorCodes.ValidationFailed) =>
        new(code, message, ErrorType.Validation);

    public static Error ValidationFields(
        IReadOnlyDictionary<string, string[]> fieldErrors,
        string message) =>
        new(ErrorCodes.ValidationFailed, message, ErrorType.Validation, fieldErrors);

    public static Error Unauthorized(string message, string code = ErrorCodes.Unauthorized) =>
        new(code, message, ErrorType.Unauthorized);

    public static Error Forbidden(string message, string code = ErrorCodes.Forbidden) =>
        new(code, message, ErrorType.Forbidden);

    public static Error NotFound(string message, string code = ErrorCodes.NotFound) =>
        new(code, message, ErrorType.NotFound);

    public static Error Conflict(string message, string code = ErrorCodes.Conflict) =>
        new(code, message, ErrorType.Conflict);

    public static Error Locked(string message, string code) =>
        new(code, message, ErrorType.Locked);
}
