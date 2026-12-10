namespace Elmahata.Application.Imports;

/// <summary>The SHA-256 of a file, as 64 lowercase hex characters.</summary>
public interface IFileHasher
{
    string Hash(byte[] content);
}
