using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

public sealed class CouponsController(CouponAdministration coupons) : CampaignControllerBase
{
    [HttpGet]
    [HasPermission("Coupons.View")]
    public async Task<ActionResult<PagedResult<CouponDetails>>> List([FromQuery] CouponListQuery query, CancellationToken token) =>
        await coupons.ListAsync(query, token);

    [HttpGet("{id:long}")]
    [HasPermission("Coupons.View")]
    public Task<ActionResult<CouponDetails>> Get(long id, CancellationToken token) =>
        RespondAsync(coupons.GetAsync(id, token));

    [HttpPost]
    [HasPermission("Coupons.Create")]
    [Idempotent]
    public Task<ActionResult<CouponDetails>> Create(CreateCouponRequest request, CancellationToken token) =>
        RespondAsync(coupons.CreateAsync(request, token), created: true);

    [HttpPut("{id:long}")]
    [HasPermission("Coupons.Update")]
    [Idempotent]
    public Task<ActionResult<CouponDetails>> Update(long id, UpdateCouponRequest request, CancellationToken token) =>
        RespondAsync(coupons.UpdateAsync(id, request, token));

    [HttpPost("{id:long}/publish")]
    [HasPermission("Coupons.Approve")]
    [Idempotent]
    public Task<ActionResult<CouponDetails>> Publish(long id, CouponVersionRequest request, CancellationToken token) =>
        RespondAsync(coupons.SetPublicationAsync(id, request, publish: true, token));

    [HttpPost("{id:long}/stop")]
    [HasPermission("Coupons.Approve")]
    [Idempotent]
    public Task<ActionResult<CouponDetails>> Stop(long id, CouponVersionRequest request, CancellationToken token) =>
        RespondAsync(coupons.SetPublicationAsync(id, request, publish: false, token));

    [HttpPost("{id:long}/distributions")]
    [HasPermission("Coupons.Distribute")]
    [Idempotent]
    public Task<ActionResult<CouponDistributionDetails>> Distribute(long id, DistributeCouponRequest request, CancellationToken token) =>
        RespondAsync(coupons.DistributeAsync(id, request, token));

    [HttpGet("{id:long}/usage")]
    [HasPermission("Coupons.View")]
    public Task<ActionResult<PagedResult<CouponUseDetails>>> Usage(long id, [FromQuery] CouponListQuery query, CancellationToken token) =>
        RespondAsync(coupons.UsageAsync(id, query, token));
}
