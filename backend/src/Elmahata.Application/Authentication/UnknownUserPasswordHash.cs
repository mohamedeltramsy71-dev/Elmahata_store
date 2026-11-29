using Elmahata.Application.Abstractions;

namespace Elmahata.Application.Authentication;

/// <summary>
/// Does the work of a password check when there is no password to check,
/// so the response time does not show whether a user name exists.
/// </summary>
public sealed class UnknownUserPasswordHash
{
    private readonly IPasswordHasher _passwordHasher;
    private readonly string _hash;

    public UnknownUserPasswordHash(IPasswordHasher passwordHasher)
    {
        ArgumentNullException.ThrowIfNull(passwordHasher);

        _passwordHasher = passwordHasher;
        _hash = passwordHasher.Hash(Guid.NewGuid().ToString("N"));
    }

    /// <summary>Always fails.</summary>
    public bool Verify(string password)
    {
        _ = _passwordHasher.Verify(password, _hash);

        return false;
    }
}
