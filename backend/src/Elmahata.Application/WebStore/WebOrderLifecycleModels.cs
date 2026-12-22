using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;

namespace Elmahata.Application.WebStore;

public sealed class WebOrderRejectRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class WebOrderRequoteRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CompanyId { get; init; }

    public bool RemoveCoupon { get; init; }
}

public sealed class WebOrderAcceptQuoteRequest
{
    public Guid QuoteId { get; init; }
}

public sealed record WebOrderChange(Guid Id, WebOrderStatus Status, DateTime ExpiresAtUtc);
public sealed record WebOrderExpiry(int BranchId, long OrderId);
public sealed record WebOrderReviewItem(long Id, Guid PublicId, string Number, WebOrderStatus Status, DateTime ExpiresAtUtc);
