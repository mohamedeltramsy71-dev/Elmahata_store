using Elmahata.Domain.Common;

namespace Elmahata.Domain.Promotions;

/// <summary>The quantity newly returned from a web price line by one order correction.</summary>
public sealed class WebPriceReturn : IAppendOnly
{
    public long PriceLineId { get; set; }
    public PriceLine Line { get; set; } = null!;
    public string EventKey { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}
