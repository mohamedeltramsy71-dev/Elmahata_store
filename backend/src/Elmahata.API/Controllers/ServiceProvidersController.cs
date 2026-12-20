using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.ServiceProviders;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ServiceProvidersController(ServiceDirectory directory) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("ServiceProviders.View")]
    public async Task<ActionResult<PagedResult<ServiceCompanyDetails>>> List([FromQuery] ServiceCompanyQuery query, CancellationToken token)
    {
        var result = await directory.ListCompaniesAsync(query, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpGet("{id:long}", Name = nameof(GetCompany))]
    [HasPermission("ServiceProviders.View")]
    public async Task<ActionResult<ServiceCompanyDetails>> GetCompany(long id, CancellationToken token)
    {
        var result = await directory.GetCompanyAsync(id, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("ServiceProviders.Create")]
    public async Task<ActionResult<ServiceCompanyDetails>> Create(CreateServiceCompanyRequest request, CancellationToken token)
    {
        var result = await directory.CreateCompanyAsync(request, token);
        return result.IsSuccess
            ? CreatedAtRoute(nameof(GetCompany), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:long}")]
    [HasPermission("ServiceProviders.Update")]
    public async Task<ActionResult<ServiceCompanyDetails>> Rename(long id, RenameServiceDirectoryRequest request, CancellationToken token)
    {
        var result = await directory.RenameCompanyAsync(id, request, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/disable")]
    [HasPermission("ServiceProviders.Delete")]
    public async Task<ActionResult<ServiceCompanyDetails>> Disable(long id, StopServiceDirectoryRequest request, CancellationToken token)
    {
        var result = await directory.DisableCompanyAsync(id, request, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/machines")]
    [HasPermission("ServiceProviders.View")]
    public async Task<ActionResult<PagedResult<ServiceMachineDetails>>> Machines(long id, [FromQuery] ServiceDirectoryQuery query, CancellationToken token)
    {
        var result = await directory.ListMachinesAsync(id, query, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/machines")]
    [HasPermission("ServiceProviders.Create")]
    public async Task<ActionResult<ServiceMachineDetails>> RegisterMachine(long id, RegisterServiceMachineRequest request, CancellationToken token)
    {
        var result = await directory.RegisterMachineAsync(id, request, token);
        return result.IsSuccess
            ? CreatedAtRoute(nameof(ServiceMachinesController.GetMachine), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }
}
