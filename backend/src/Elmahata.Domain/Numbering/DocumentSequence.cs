using Elmahata.Domain.Branches;

namespace Elmahata.Domain.Numbering;

/// <summary>The last number used for one document type of a branch.</summary>
public class DocumentSequence
{
    public int Id { get; set; }

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public DocumentType DocType { get; set; }

    /// <summary>Zero means numbering does not restart every year.</summary>
    public short Year { get; set; }

    public string? Prefix { get; set; }

    public long LastNumber { get; set; }

    public byte[] RowVersion { get; set; } = [];
}
