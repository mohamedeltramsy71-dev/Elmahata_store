using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Shipping;

public class ShippingRateSelection
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int CompanyId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int GovernorateId { get; init; }
}

public sealed class SaleShippingRateSelection : ShippingRateSelection
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ExpectedRateId { get; init; }
}

public sealed class QuoteShippingRateRequest : ShippingRateSelection
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }
}

public sealed record ShippingQuote(int BranchId, int CompanyId, string CompanyName, int GovernorateId,
    string GovernorateName, long RateId, decimal Amount, DateTime EffectiveFromUtc, DateTime? EffectiveToUtc, DateTime QuotedAtUtc);
