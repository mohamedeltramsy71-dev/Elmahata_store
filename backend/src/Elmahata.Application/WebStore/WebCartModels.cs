using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.WebStore;

public sealed class WebCartQuantityRequest
{
    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }
}

public sealed class WebCartMergeRequest
{
    public bool Confirm { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public byte[] GuestVersion { get; init; } = [];
    public byte[]? AccountVersion { get; init; }
}

public sealed class WebFavoriteRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long ListingId { get; init; }
}

public sealed record WebCartLineDetails(long ListingVariantId, long? ListingId, string? Title, string? VariantName,
    int Quantity, bool IsExtra, bool Available, decimal? UnitPrice);
public sealed record WebCartDetails(long? Id, byte[]? Version, IReadOnlyList<WebCartLineDetails> Items);
public sealed record WebCartMergePreview(WebCartDetails Guest, WebCartDetails Account);
public sealed record WebFavoriteDetails(long ListingId, string Slug, string Title, DateTime CreatedAtUtc);
public sealed record WebFavoriteCursor(DateTimeOffset CreatedAtUtc, long Id);
public sealed record WebFavoritePage(IReadOnlyList<WebFavoriteDetails> Items, WebFavoriteCursor? Next);
