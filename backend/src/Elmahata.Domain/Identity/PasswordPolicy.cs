namespace Elmahata.Domain.Identity;

/// <summary>The rules every new password must follow.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;
    public const int MaxLength = 128;

    /// <summary>Returns the broken rules. An empty list means the password is accepted.</summary>
    public static IReadOnlyList<PasswordViolation> Check(string password, string userName)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(userName);

        var violations = new List<PasswordViolation>();

        if (password.Length < MinLength)
        {
            violations.Add(PasswordViolation.TooShort);
        }

        if (password.Length > MaxLength)
        {
            violations.Add(PasswordViolation.TooLong);
        }

        if (!password.Any(char.IsLetter))
        {
            violations.Add(PasswordViolation.MissingLetter);
        }

        if (!password.Any(char.IsDigit))
        {
            violations.Add(PasswordViolation.MissingDigit);
        }

        if (string.Equals(password, userName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            violations.Add(PasswordViolation.MatchesUserName);
        }

        return violations;
    }
}
