namespace Elmahata.Application.Authentication;

/// <summary>The current user and what they may do, so a client can hide the rest.</summary>
public sealed record UserProfile(AuthUser User, IReadOnlyList<string> Permissions);
