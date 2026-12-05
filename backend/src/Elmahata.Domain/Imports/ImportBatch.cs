using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Imports;

/// <summary>One uploaded file of products and opening stock.</summary>
public class ImportBatch : AuditableEntity, IBranchOwned
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public ImportKind Kind { get; set; }

    public string FileName { get; set; } = string.Empty;

    /// <summary>SHA-256 of the file, so it is not applied twice.</summary>
    public string FileHash { get; set; } = string.Empty;

    public ImportStatus Status { get; set; }

    public int TotalRows { get; set; }

    public int ValidRows { get; set; }

    public int ErrorRows { get; set; }

    public string? ReportJson { get; set; }

    public DateTime? AppliedAtUtc { get; set; }

    public int? AppliedById { get; set; }
}

public enum ImportKind : byte
{
    ProductsAndOpeningStock = 1,
}

public enum ImportStatus : byte
{
    Previewed = 1,
    Applied = 2,
    Failed = 3,
    Discarded = 4,
}
