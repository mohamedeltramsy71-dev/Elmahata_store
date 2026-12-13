using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Domain.Promotions;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

public sealed class ProductDiscountsController(
    PromotionCampaignService campaigns, PromotionQuoteService quotes, CampaignCatalog catalog) : CampaignControllerBase
{
    private static readonly CampaignScope Scope = new(PromotionChannel.Store, PromotionKind.Product);

    [HttpGet]
    [HasPermission("ProductDiscounts.View")]
    public Task<ActionResult<PagedResult<CampaignListItem>>> List([FromQuery] CampaignListQuery query, CancellationToken token) =>
        RespondAsync(campaigns.ListAsync(Scope, query, token));

    [HttpGet("{id:long}")]
    [HasPermission("ProductDiscounts.View")]
    public Task<ActionResult<CampaignDetails>> Get(long id, CancellationToken token) =>
        RespondAsync(campaigns.GetAsync(Scope, id, token));

    [HttpGet("variants")]
    [HasPermission("ProductDiscounts.View")]
    public async Task<ActionResult<PagedResult<CampaignVariant>>> Variants(
        [FromQuery] VariantSearchQuery query, [FromQuery] string? code, CancellationToken token) =>
        await catalog.SearchAsync(Scope.Channel, query, code, token);

    [HttpPost]
    [HasPermission("ProductDiscounts.Create")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Create(CreateCampaignRequest request, CancellationToken token) =>
        RespondAsync(campaigns.CreateAsync(Scope, request, token), created: true);

    [HttpPut("{id:long}")]
    [HasPermission("ProductDiscounts.Update")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Update(long id, UpdateCampaignRequest request, CancellationToken token) =>
        RespondAsync(campaigns.UpdateAsync(Scope, id, request, token));

    [HttpPost("{id:long}/publish")]
    [HasPermission("ProductDiscounts.Approve")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Publish(long id, CampaignVersionRequest request, CancellationToken token) =>
        RespondAsync(campaigns.ChangePublicationAsync(Scope, id, request, publish: true, token));

    [HttpPost("{id:long}/stop")]
    [HasPermission("ProductDiscounts.Approve")]
    [Idempotent]
    public Task<ActionResult<CampaignDetails>> Stop(long id, CampaignVersionRequest request, CancellationToken token) =>
        RespondAsync(campaigns.ChangePublicationAsync(Scope, id, request, publish: false, token));

    [HttpPost("{id:long}/preview")]
    [HasPermission("ProductDiscounts.View")]
    public Task<ActionResult<IReadOnlyList<CampaignProductQuote>>> Preview(long id, CancellationToken token) =>
        RespondAsync(quotes.PreviewProductAsync(Scope, id, token));

    [HttpGet("active")]
    [HasPermission("ProductDiscounts.View")]
    public Task<ActionResult<CampaignProductQuote>> Active(
        [FromQuery] int variantId, [FromQuery] int? branchId, [FromQuery] int? customerId, CancellationToken token) =>
        RespondAsync(quotes.ActiveProductAsync(Scope, variantId, branchId, customerId, token));
}
