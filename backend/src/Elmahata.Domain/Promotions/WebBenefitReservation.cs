namespace Elmahata.Domain.Promotions;

public enum WebBenefitStatus : byte
{
    Pending = 1,
    Confirmed = 2,
    Released = 3,
    Expired = 4,
}

/// <summary>The reservation associated with one immutable web price document.</summary>
public sealed class WebBenefitReservation
{
    public long PriceDocumentId { get; set; }
    public PriceDocument Document { get; set; } = null!;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConfirmedAtUtc { get; set; }
    public WebBenefitStatus Status { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
