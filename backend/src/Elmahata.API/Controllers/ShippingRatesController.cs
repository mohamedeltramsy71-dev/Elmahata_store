using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingRatesController(ShippingRateService rates, ShippingQuoteService quotes) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("ShippingRates.View")]
    public async Task<ActionResult<PagedResult<ShippingRateDetails>>> List(
        [FromQuery] ShippingRateListQuery query, CancellationToken token) =>
        await rates.ListAsync(query, token);

    [HttpPost("quote")]
    [HasPermission("Sales.Create")]
    public async Task<ActionResult<ShippingQuote>> Quote(QuoteShippingRateRequest request, CancellationToken token)
    {
        var result = await quotes.QuoteAsync(request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:long}", Name = nameof(GetShippingRate))]
    [HasPermission("ShippingRates.View")]
    public async Task<ActionResult<ShippingRateDetails>> GetShippingRate(long id, CancellationToken token)
    {
        var result = await rates.GetAsync(id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("ShippingRates.Update")]
    public async Task<ActionResult<ShippingRateDetails>> Publish(PublishShippingRateRequest request, CancellationToken token)
    {
        var result = await rates.PublishAsync(request, token);
        return result.IsSuccess
            ? CreatedAtRoute(nameof(GetShippingRate), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/stop")]
    [HasPermission("ShippingRates.Update")]
    public async Task<ActionResult<ShippingRateDetails>> Stop(long id, StopShippingRateRequest request, CancellationToken token)
    {
        var result = await rates.StopAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
