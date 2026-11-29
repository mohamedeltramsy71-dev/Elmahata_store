namespace Elmahata.Application.Common;

/// <summary>Category of an expected failure. The API layer maps it to an HTTP status.</summary>
public enum ErrorType
{
    Validation = 1,
    Unauthorized = 2,
    Forbidden = 3,
    NotFound = 4,
    Conflict = 5,
    Locked = 6,
}
