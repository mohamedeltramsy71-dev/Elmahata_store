using System.Security.Cryptography;
using Elmahata.Application.Imports;

namespace Elmahata.Infrastructure.Imports;

internal sealed class Sha256FileHasher : IFileHasher
{
    public string Hash(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        return Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
    }
}
