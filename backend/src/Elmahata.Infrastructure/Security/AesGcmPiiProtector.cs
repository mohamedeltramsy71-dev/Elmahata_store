using System.Security.Cryptography;
using System.Text;
using Elmahata.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Elmahata.Infrastructure.Security;

/// <summary>
/// Encrypts sensitive data with AES-256-GCM and hashes lookup values with HMAC-SHA256
/// using independent keys derived via HKDF-SHA256.
/// </summary>
public sealed class AesGcmPiiProtector : IPiiProtector
{
    private const byte FormatVersion = 1;
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int HeaderSize = 1 + NonceSize + TagSize;

    private static readonly byte[] EncryptionInfo = "elmahata-pii-aes256gcm-v1"u8.ToArray();
    private static readonly byte[] LookupHashInfo = "elmahata-pii-hmacsha256-v1"u8.ToArray();

    private readonly byte[] _encryptionKey;
    private readonly byte[] _hashKey;

    public AesGcmPiiProtector(IOptions<PiiEncryptionSettings> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var masterKey = Encoding.UTF8.GetBytes(options.Value.PiiEncryptionKey);
        _encryptionKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, KeySize, info: EncryptionInfo);
        _hashKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, KeySize, info: LookupHashInfo);
    }

    public string ProtectText(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);

        var bytes = Encoding.UTF8.GetBytes(plaintext);
        return Convert.ToBase64String(ProtectBytes(bytes));
    }

    public string UnprotectText(string ciphertext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ciphertext);

        var bytes = Convert.FromBase64String(ciphertext);
        return Encoding.UTF8.GetString(UnprotectBytes(bytes));
    }

    public byte[] ProtectBytes(byte[] plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);

        var output = new byte[HeaderSize + plaintext.Length];
        output[0] = FormatVersion;

        var nonce = output.AsSpan(1, NonceSize);
        var tag = output.AsSpan(1 + NonceSize, TagSize);
        var ciphertext = output.AsSpan(HeaderSize);

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);

        return output;
    }

    public byte[] UnprotectBytes(byte[] ciphertext)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);

        if (ciphertext.Length < HeaderSize || ciphertext[0] != FormatVersion)
        {
            throw new CryptographicException("The protected payload has an invalid format.");
        }

        var nonce = ciphertext.AsSpan(1, NonceSize);
        var tag = ciphertext.AsSpan(1 + NonceSize, TagSize);
        var encrypted = ciphertext.AsSpan(HeaderSize);
        var plaintext = new byte[encrypted.Length];

        using var aes = new AesGcm(_encryptionKey, TagSize);
        aes.Decrypt(nonce, encrypted, tag, plaintext);

        return plaintext;
    }

    public string ComputeLookupHash(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var data = Encoding.UTF8.GetBytes(value.Trim());
        var hash = HMACSHA256.HashData(_hashKey, data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
