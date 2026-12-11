using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Suppliers;

namespace Elmahata.Application.Suppliers;

public sealed class SupplierStatementQuery
{
    public int? BranchId { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    [EnumDataType(typeof(SupplierEntryType), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierEntryType? Type { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class SupplierAccountAdjustmentRequest
{
    /// <summary>Only for users who work in every branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    /// <summary>Signed amount: positive increases what is owed to the supplier; negative decreases it.</summary>
    [Range(typeof(decimal), "-1000000000", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal Amount { get; init; }

    /// <summary>Set true to record an opening balance entry instead of a regular adjustment.</summary>
    public bool IsOpeningBalance { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record SupplierEntryItem(
    long Id,
    int BranchId,
    SupplierEntryType Type,
    decimal Amount,
    decimal BalanceAfter,
    DocumentType? SourceType,
    long? SourceId,
    long? ReversalOfEntryId,
    string? Reason,
    DateTime CreatedAtUtc,
    int? CreatedById);

public sealed record SupplierStatementDetails(
    int SupplierId,
    string SupplierName,
    int BranchId,
    string BranchName,
    decimal CurrentBalance,
    decimal OpeningBalance,
    decimal PeriodAdditions,
    decimal PeriodReductions,
    PagedResult<SupplierEntryItem> Entries);