namespace Elmahata.Domain.Identity;

public enum PasswordViolation
{
    TooShort,
    TooLong,
    MissingLetter,
    MissingDigit,
    MatchesUserName,
}
