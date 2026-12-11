using Elmahata.Domain.Common;

namespace Elmahata.Domain.Suppliers;

/// <summary>Encrypted national ID and ID card images for an individual seller (1:1 with Supplier).</summary>
public class SupplierIdentity : AuditableEntity
{
    public int SupplierId { get; init; }

    public Supplier Supplier { get; init; } = null!;

    public string NationalIdEncrypted { get; set; } = null!;

    /// <summary>Keyed SHA-256 hash used for uniqueness and lookup without decryption.</summary>
    public string NationalIdHash { get; set; } = null!;

    public string NationalIdLast4 { get; set; } = null!;

    public byte[]? FrontImageEncrypted { get; set; }

    public string? FrontImageContentType { get; set; }

    public byte[]? BackImageEncrypted { get; set; }

    public string? BackImageContentType { get; set; }
}
