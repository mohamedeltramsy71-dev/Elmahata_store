using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Domain.Promotions;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

public sealed class OffersController(
    PromotionCampaignService campaigns, PromotionQuoteService quotes, CampaignCatalog catalog) : CampaignControllerBase
{
    private static readonly CampaignScope Scope = new(PromotionChannel.Web, PromotionKind.BasketExtra);

    [HttpGet]
    [HasPermission("Offers.View")]
    public Task<ActionResult<PagedResult<CampaignListItem>>> List([FromQuery] CampaignListQuery query, CancellationToken token) =>
        RespondAsync(campaigns.ListAsync(Scope, query, token));

    [HttpGet("{id:long}")]
    [HasPermission("Offers.View")]
    public Task<ActionResult<CampaignDetails>> Get(long id, CancellationToken token) =>
        RespondAsync(campaigns.GetAsync(Scope, id, token));

    [HttpGet("variants")]
    [HasPermission("Offers.View")]
    public async Task<ActionResult<PagedResult<CampaignVariant>>> Variants(
        [FromQuery] VariantSearchQuery query, [FromQuery] string? code, CancellationToken token) =>
        await catalog.SearchAsync(Scope.Channel, query, code, token);

    [HttpPost]
    [HasPermission("Offers.Create")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Create(CreateCampaignRequest request, CancellationToken token) =>
        RespondAsync(campaigns.CreateAsync(Scope, request, token), created: true);

    [HttpPut("{id:long}")]
    [HasPermission("Offers.Update")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Update(long id, UpdateCampaignRequest request, CancellationToken token) =>
        RespondAsync(campaigns.UpdateAsync(Scope, id, request, token));

    [HttpPost("{id:long}/publish")]
    [HasPermission("Offers.Approve")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Publish(long id, CampaignVersionRequest request, CancellationToken token) =>
        RespondAsync(campaigns.ChangePublicationAsync(Scope, id, request, publish: true, token));

    [HttpPost("{id:long}/stop")]
    [HasPermission("Offers.Approve")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Stop(long id, CampaignVersionRequest request, CancellationToken token) =>
        RespondAsync(campaigns.ChangePublicationAsync(Scope, id, request, publish: false, token));

    [HttpPost("{id:long}/preview")]
    [HasPermission("Offers.View")]
    public Task<ActionResult<IReadOnlyList<BasketCampaignQuote>>> Preview(long id, BasketCampaignRequest request, CancellationToken token) =>
        RespondAsync(quotes.QuoteBasketAsync(id, request, token));

    [HttpPost("active")]
    [HasPermission("Offers.View")]
    public Task<ActionResult<IReadOnlyList<BasketCampaignQuote>>> Active(BasketCampaignRequest request, CancellationToken token) =>
        RespondAsync(quotes.QuoteBasketAsync(null, request, token));
}
