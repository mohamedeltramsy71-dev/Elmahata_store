using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Shipping;

namespace Elmahata.Application.Shipping;

public sealed record CarrierSettlementLine(long ShippingOrderId, decimal AppliedAmount);

public class CarrierSettlementPreviewRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int CompanyId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(1, ErrorMessage = "حدد شحنة واحدة على الأقل.")]
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public CarrierSettlementLine[] Lines { get; init; } = [];
}

public sealed class PostCarrierSettlementRequest : CarrierSettlementPreviewRequest
{
    public Guid ClientSettlementKey { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? AccountId { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ExternalReference { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }
}

public sealed record CarrierSettlementPreview(int CompanyId, int BranchId, decimal NetAmount,
    bool MovesMoney, IReadOnlyList<CarrierAllocation> Allocations);

public sealed record PostedCarrierSettlement(long Id, string Number, int CompanyId, int BranchId, decimal NetAmount,
    DateTime PostedAtUtc, long? MoneyTransactionId, IReadOnlyList<CarrierSettlementLine> Lines, long? ReversalOfId = null);

public sealed class ReverseCarrierSettlementRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public Guid ClientSettlementKey { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}
