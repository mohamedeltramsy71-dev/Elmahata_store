using System.Security.Cryptography;
using System.Text;
using Elmahata.Application.Abstractions;
using Microsoft.IdentityModel.Tokens;

namespace Elmahata.Infrastructure.Security;

/// <summary>
/// Random 256 bit tokens, stored as SHA-256. A fast hash is enough here:
/// unlike a password, the token cannot be guessed.
/// </summary>
public sealed class RefreshTokenGenerator : IRefreshTokenGenerator
{
    private const int TokenSize = 32;

    public string Create() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(TokenSize));

    public string Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
