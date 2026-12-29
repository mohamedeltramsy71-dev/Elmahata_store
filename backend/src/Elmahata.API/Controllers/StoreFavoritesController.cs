using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[CustomerSessionRequired]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreFavoritesController(WebStoreIdentity identity, WebFavorites favorites) : ApiControllerBase
{
    private const string Path = "~/api/v1/store/me/favorites";

    [HttpGet(Path)]
    public async Task<ActionResult<IReadOnlyList<WebFavoriteDetails>>> Get(CancellationToken token)
    {
        var owner = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        return owner.IsSuccess ? Ok(await favorites.ReadAsync(owner.Value, token)) : owner.Error.ToResponse();
    }

    [HttpGet(Path + "/page")]
    public async Task<ActionResult<WebFavoritePage>> Page([FromQuery] DateTimeOffset? beforeCreatedAtUtc, [FromQuery] long? beforeId,
        [FromQuery] int pageSize = 20, CancellationToken token = default)
    {
        var owner = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        if (owner.IsFailure) return owner.Error.ToResponse();

        var result = await favorites.PageAsync(owner.Value, pageSize, beforeCreatedAtUtc, beforeId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost(Path)]
    public async Task<IActionResult> Add(WebFavoriteRequest request, CancellationToken token)
    {
        var owner = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        var result = await favorites.AddAsync(owner.Value, request.ListingId, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpDelete(Path + "/{id:long}")]
    public async Task<IActionResult> Remove(long id, CancellationToken token)
    {
        var owner = await identity.ResolveCustomerAsync(CustomerSessionAuthentication.AccountId(User), token);
        if (owner.IsFailure)
        {
            return owner.Error.ToResponse();
        }

        await favorites.RemoveAsync(owner.Value, id, token);
        return NoContent();
    }
}
