using System.Security.Cryptography;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;

namespace Elmahata.Infrastructure.Security;

/// <summary>Draws temporary passwords from a cryptographically secure source.</summary>
public sealed class TemporaryPasswordGenerator : ITemporaryPasswordGenerator
{
    public const int Length = 12;

    // Without 0, O, 1, l and I, which are easy to confuse when read out or copied by hand.
    public const string Characters = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public string Create(string userName)
    {
        ArgumentNullException.ThrowIfNull(userName);

        string password;

        // A random text may miss a letter or a digit, so it is drawn until the rules accept it.
        do
        {
            password = RandomNumberGenerator.GetString(Characters, Length);
        }
        while (PasswordPolicy.Check(password, userName).Count > 0);

        return password;
    }
}
