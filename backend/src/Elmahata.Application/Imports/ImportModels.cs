using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Imports;

namespace Elmahata.Application.Imports;

/// <summary>A problem or a remark about one cell of the file.</summary>
public sealed record ImportIssue(int Row, string Column, string Message);

public sealed record MissingValue(string Attribute, string Value);

/// <summary>What the file names that does not exist yet. It is created only when the import is applied with createMissing.</summary>
public sealed record ImportMissing(
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> Brands,
    IReadOnlyList<string> Attributes,
    IReadOnlyList<MissingValue> Values)
{
    public static ImportMissing None { get; } = new([], [], [], []);

    public bool Any => Categories.Count + Brands.Count + Attributes.Count + Values.Count > 0;
}

public sealed record ImportSummary(
    int Rows,
    int NewProducts,
    int UpdatedProducts,
    int NewVariants,
    int UpdatedVariants,
    int Units,
    int OpeningQuantity);

/// <summary>What a preview found. The lists stop at 1000, the totals do not.</summary>
public sealed record ImportReport(
    ImportSummary Summary,
    ImportMissing Missing,
    IReadOnlyList<ImportIssue> Errors,
    int TotalErrors,
    IReadOnlyList<ImportIssue> Warnings,
    int TotalWarnings)
{
    public static ImportReport Empty { get; } = new(
        new ImportSummary(0, 0, 0, 0, 0, 0, 0),
        ImportMissing.None,
        [],
        0,
        [],
        0);
}

public sealed record ImportBatchItem(
    long Id,
    int BranchId,
    string FileName,
    ImportStatus Status,
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    DateTime? AppliedAtUtc,
    int? AppliedById);

public sealed record ImportBatchDetails(ImportBatchItem Batch, ImportReport Report);

/// <summary>What applying a file did.</summary>
public sealed record ImportApplyResult(ImportBatchItem Batch, ImportSummary Summary, ImportMissing Created);

/// <summary>What is kept in the report of a batch. The rows are kept only when the file has no error, so that it can be applied.</summary>
public sealed record ImportBatchDocument(ImportReport Report, IReadOnlyList<SheetRow>? Rows);

public sealed class ImportListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public ImportStatus? Status { get; init; }

    public int? BranchId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}
