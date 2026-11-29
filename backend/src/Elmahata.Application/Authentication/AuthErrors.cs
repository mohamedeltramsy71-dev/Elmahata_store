using Elmahata.Application.Common;

namespace Elmahata.Application.Authentication;

public static class AuthErrors
{
    public static Error InvalidCredentials { get; } = Error.Unauthorized(
        "اسم المستخدم أو كلمة المرور غير صحيحة.",
        ErrorCodes.InvalidCredentials);

    public static Error AccountLocked { get; } = Error.Locked(
        "الحساب مقفول مؤقتاً بسبب محاولات فاشلة متكررة. حاول لاحقاً.",
        ErrorCodes.AccountLocked);

    public static Error AccountDisabled { get; } = Error.Forbidden(
        "الحساب موقوف.",
        ErrorCodes.AccountDisabled);

    public static Error InvalidRefreshToken { get; } = Error.Unauthorized(
        "انتهت الجلسة. سجّل الدخول من جديد.",
        ErrorCodes.InvalidRefreshToken);

    public static Error NotSignedIn { get; } = Error.Unauthorized("يجب تسجيل الدخول.");

    public static Error WrongCurrentPassword { get; } = Error.Validation(
        "كلمة المرور الحالية غير صحيحة.",
        ErrorCodes.WrongCurrentPassword);

    public static Error PasswordUnchanged { get; } = Error.Validation(
        "كلمة المرور الجديدة يجب أن تختلف عن الحالية.",
        ErrorCodes.PasswordUnchanged);
}
