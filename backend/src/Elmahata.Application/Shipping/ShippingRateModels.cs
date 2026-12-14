using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Shipping;

public sealed class PublishShippingRateRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int CompanyId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int GovernorateId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? Amount { get; init; }

    public DateTime? EffectiveFromUtc { get; init; }
}

public sealed class StopShippingRateRequest
{
    public DateTime? EffectiveToUtc { get; init; }
}

public sealed class ShippingRateListQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CompanyId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? GovernorateId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed record ShippingRateDetails(long Id, int CompanyId, int GovernorateId, decimal Amount,
    DateTime EffectiveFromUtc, DateTime? EffectiveToUtc, int CreatedById, DateTime CreatedAtUtc);
