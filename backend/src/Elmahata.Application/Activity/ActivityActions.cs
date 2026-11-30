namespace Elmahata.Application.Activity;

/// <summary>
/// The recorded operations. Records keep these values and clients filter by them,
/// so existing values never change. Each feature adds its own.
/// </summary>
public static class ActivityActions
{
    public const string UserSignedIn = "User.SignedIn";
    public const string UserLockedOut = "User.LockedOut";
    public const string UserPasswordChanged = "User.PasswordChanged";
}
