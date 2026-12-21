using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[CustomerSessionRequired]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreAddressesController(CustomerAddresses addresses) : ApiControllerBase
{
    private const string Path = "~/api/v1/store/me/addresses";

    [HttpGet(Path)]
    public async Task<ActionResult<IReadOnlyList<WebAddressDetails>>> Get(CancellationToken token) =>
        Ok(await addresses.ListAsync(CustomerSessionAuthentication.AccountId(User), token));

    [HttpPost(Path)]
    public Task<ActionResult<WebAddressDetails>> Create(WebAddressRequest request, CancellationToken token) =>
        Save(null, request, token);

    [HttpPut(Path + "/{id:long}")]
    public Task<ActionResult<WebAddressDetails>> Update(long id, WebAddressRequest request, CancellationToken token) =>
        Save(id, request, token);

    [HttpDelete(Path + "/{id:long}")]
    public async Task<IActionResult> Remove(long id, CancellationToken token)
    {
        var result = await addresses.DisableAsync(CustomerSessionAuthentication.AccountId(User), id, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    private async Task<ActionResult<WebAddressDetails>> Save(long? id, WebAddressRequest request, CancellationToken token)
    {
        var result = await addresses.SaveAsync(CustomerSessionAuthentication.AccountId(User), id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
