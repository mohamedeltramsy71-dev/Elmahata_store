namespace Elmahata.Application.Abstractions;

public interface ITemporaryPasswordGenerator
{
    /// <summary>
    /// Makes the password the owner hands to a staff member, who replaces it at the first sign in.
    /// </summary>
    string Create(string userName);
}
