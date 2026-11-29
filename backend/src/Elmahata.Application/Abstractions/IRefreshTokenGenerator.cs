namespace Elmahata.Application.Abstractions;

public interface IRefreshTokenGenerator
{
    /// <summary>A new random token. It is given to the client and never stored.</summary>
    string Create();

    /// <summary>The value stored in the database for a token.</summary>
    string Hash(string token);
}
