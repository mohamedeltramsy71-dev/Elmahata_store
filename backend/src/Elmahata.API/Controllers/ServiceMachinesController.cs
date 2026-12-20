using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.ServiceProviders;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ServiceMachinesController(ServiceDirectory directory, ServiceTopUps topUps, ServiceDays days) : ApiControllerBase
{
    [HttpPost("{id:long}/days/{date}/corrections")]
    [HasPermission("ServiceProviders.Correct")]
    [Idempotent]
    public async Task<ActionResult<ServiceCorrectionResult>> CorrectDay(long id, DateOnly date, CorrectServiceDayRequest request,
        CancellationToken token)
    {
        var result = await days.CorrectAsync(id, date, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/days/{date}")]
    [HasPermission("ServiceProviders.View")]
    public async Task<ActionResult<ServiceDayDetails>> PreviewDay(long id, DateOnly date, CancellationToken token)
    {
        var result = await days.PreviewAsync(id, date, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/days/{date}/close")]
    [HasPermission("ServiceProviders.CloseDay")]
    [Idempotent]
    public async Task<ActionResult<ServiceDayDetails>> CloseDay(long id, DateOnly date, CloseServiceDayRequest request, CancellationToken token)
    {
        var result = await days.CloseAsync(id, date, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/top-ups")]
    [HasPermission("ServiceProviders.View")]
    public async Task<ActionResult<ServiceTopUpHistory>> ListTopUps(long id, [FromQuery] ServiceTopUpQuery query, CancellationToken token)
    {
        var result = await topUps.ListAsync(id, query, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/top-ups")]
    [HasPermission("ServiceProviders.TopUp")]
    [Idempotent]
    public async Task<ActionResult<ServiceTopUpResult>> RecordTopUp(long id, RecordServiceTopUpRequest request, CancellationToken token)
    {
        var result = await topUps.RecordAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/top-ups/{topUpId:long}/reverse")]
    [HasPermission("ServiceProviders.Correct")]
    [Idempotent]
    public async Task<ActionResult<ServiceTopUpResult>> ReverseTopUp(long id, long topUpId, ReverseServiceTopUpRequest request,
        CancellationToken token)
    {
        var result = await topUps.ReverseAsync(id, topUpId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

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
