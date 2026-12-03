using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>
/// The settings of the shop. Without a branch the owner works with the general settings,
/// and staff work with the settings of their own branch.
/// </summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SettingsController : ApiControllerBase
{
    private readonly SettingsReader _reader;
    private readonly SettingsService _settings;

    public SettingsController(SettingsReader reader, SettingsService settings)
    {
        _reader = reader;
        _settings = settings;
    }

    [HttpGet]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<SettingsDetails>> Get(
        [FromQuery] int? branchId,
        CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(branchId, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPut]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<SettingsDetails>> Update(
        UpdateSettingsRequest request,
        [FromQuery] int? branchId,
        CancellationToken cancellationToken)
    {
        var result = await _settings.UpdateAsync(branchId, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
