using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Printing;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>The label and receipt templates of the branches.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PrintProfilesController : ApiControllerBase
{
    // Bigger uploads are refused before they are read. The logo itself may not pass 200 KB.
    private const long MaxUploadBytes = 1024 * 1024;

    private readonly PrintProfileService _profiles;
    private readonly PrintProfileReader _reader;

    public PrintProfilesController(PrintProfileService profiles, PrintProfileReader reader)
    {
        _profiles = profiles;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<IReadOnlyList<PrintProfileDetails>>> List(
        [FromQuery] PrintProfileListQuery query,
        CancellationToken cancellationToken) =>
        Ok(await _reader.ListAsync(query, cancellationToken));

    [HttpGet("{id:int}")]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<PrintProfileDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<PrintProfileDetails>> Create(
        CreatePrintProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _profiles.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        return CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("{id:int}")]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<PrintProfileDetails>> Update(
        int id,
        UpdatePrintProfileRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _profiles.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}")]
    [HasPermission("Settings.Update")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _profiles.DeleteAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/set-default")]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<PrintProfileDetails>> SetDefault(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _profiles.SetDefaultAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/logo")]
    [HasPermission("Settings.View")]
    public async Task<IActionResult> GetLogo(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetLogoAsync(id, cancellationToken);

        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType)
            : result.Error.ToResponse();
    }

    /// <summary>The picture is sent as a form file named <c>file</c>.</summary>
    [HttpPut("{id:int}/logo")]
    [HasPermission("Settings.Update")]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<ActionResult<PrintProfileDetails>> SetLogo(
        int id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var content = file is null ? [] : await ReadAsync(file, cancellationToken);
        var result = await _profiles.SetLogoAsync(id, content, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}/logo")]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<PrintProfileDetails>> RemoveLogo(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _profiles.RemoveLogoAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    // Reads one byte more than a logo may have, which is enough to refuse a bigger file.
    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var length = (int)Math.Min(file.Length, PrintLogoFile.MaxBytes + 1L);
        var content = new byte[length];
        await using var stream = file.OpenReadStream();
        await stream.ReadExactlyAsync(content, cancellationToken);

        return content;
    }
}
