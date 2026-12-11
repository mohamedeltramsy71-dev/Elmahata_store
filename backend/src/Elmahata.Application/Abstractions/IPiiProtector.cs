namespace Elmahata.Application.Abstractions;

/// <summary>Encrypts sensitive personal data (such as national IDs and ID card images) at rest.</summary>
public interface IPiiProtector
{
    string ProtectText(string plaintext);

    string UnprotectText(string ciphertext);

    byte[] ProtectBytes(byte[] plaintext);

    byte[] UnprotectBytes(byte[] ciphertext);

    /// <summary>Computes a keyed 64-character lowercase hex hash for uniqueness and lookup.</summary>
    string ComputeLookupHash(string value);
}
