using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.ServiceProviders;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ServiceMachinesController(ServiceDirectory directory) : ApiControllerBase
{
    [HttpGet("{id:long}", Name = nameof(GetMachine))]
    [HasPermission("ServiceProviders.View")]
    public async Task<ActionResult<ServiceMachineDetails>> GetMachine(long id, CancellationToken token)
    {
        var result = await directory.GetMachineAsync(id, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:long}")]
    [HasPermission("ServiceProviders.Update")]
    public async Task<ActionResult<ServiceMachineDetails>> Rename(long id, RenameServiceDirectoryRequest request, CancellationToken token)
    {
        var result = await directory.RenameMachineAsync(id, request, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/opening-balance/correct")]
    [HasPermission("ServiceProviders.Correct")]
    public async Task<ActionResult<ServiceMachineDetails>> CorrectOpening(long id, CorrectServiceOpeningRequest request, CancellationToken token)
    {
        var result = await directory.CorrectOpeningAsync(id, request, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/retire")]
    [HasPermission("ServiceProviders.Delete")]
    public async Task<ActionResult<ServiceMachineDetails>> Retire(long id, RetireServiceMachineRequest request, CancellationToken token)
    {
        var result = await directory.RetireMachineAsync(id, request, token);
        return result.IsSuccess
            ? Ok(result.Value)
            : result.Error.ToResponse();
    }
}
