using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Suppliers;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Company suppliers and individual sellers (with encrypted ID card storage).</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SuppliersController : ApiControllerBase
{
    private const long MaxUploadBytes = 3 * 1024 * 1024;

    private readonly SupplierService _suppliers;
    private readonly SupplierReader _reader;

    public SuppliersController(SupplierService suppliers, SupplierReader reader)
    {
        _suppliers = suppliers;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Suppliers.View")]
    public async Task<ActionResult<PagedResult<SupplierSummary>>> List(
        [FromQuery] SupplierListQuery query,
        CancellationToken cancellationToken) =>
        await _reader.ListAsync(query, cancellationToken);

    [HttpGet("{id:int}")]
    [HasPermission("Suppliers.View")]
    public async Task<ActionResult<SupplierDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Suppliers.Create")]
    public async Task<ActionResult<SupplierDetails>> Create(
        CreateSupplierRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _suppliers.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("Suppliers.Update")]
    public async Task<ActionResult<SupplierDetails>> Update(
        int id,
        UpdateSupplierRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _suppliers.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}")]
    [HasPermission("Suppliers.Delete")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _suppliers.DeleteAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/identity")]
    [HasPermission("Suppliers.ViewIdentity")]
    public async Task<ActionResult<SupplierIdentityDetails>> GetIdentity(
        int id,
        CancellationToken cancellationToken)
    {
        var result = await _reader.GetIdentityAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/identity/front-image")]
    [HasPermission("Suppliers.ViewIdentity")]
    public async Task<IActionResult> GetFrontImage(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetIdentityImageAsync(id, IdentityImageSide.Front, cancellationToken);

        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType)
            : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/identity/back-image")]
    [HasPermission("Suppliers.ViewIdentity")]
    public async Task<IActionResult> GetBackImage(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetIdentityImageAsync(id, IdentityImageSide.Back, cancellationToken);

        return result.IsSuccess
            ? File(result.Value.Content, result.Value.ContentType)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}/identity/front-image")]
    [HasPermission("Suppliers.Update")]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> SetFrontImage(
        int id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var content = file is null ? [] : await ReadAsync(file, cancellationToken);
        var result = await _suppliers.SetIdentityImageAsync(id, IdentityImageSide.Front, content, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPut("{id:int}/identity/back-image")]
    [HasPermission("Suppliers.Update")]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> SetBackImage(
        int id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var content = file is null ? [] : await ReadAsync(file, cancellationToken);
        var result = await _suppliers.SetIdentityImageAsync(id, IdentityImageSide.Back, content, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}/identity/front-image")]
    [HasPermission("Suppliers.Update")]
    public async Task<IActionResult> RemoveFrontImage(int id, CancellationToken cancellationToken)
    {
        var result = await _suppliers.RemoveIdentityImageAsync(id, IdentityImageSide.Front, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}/identity/back-image")]
    [HasPermission("Suppliers.Update")]
    public async Task<IActionResult> RemoveBackImage(int id, CancellationToken cancellationToken)
    {
        var result = await _suppliers.RemoveIdentityImageAsync(id, IdentityImageSide.Back, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    private static async Task<byte[]> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var length = (int)Math.Min(file.Length, SupplierIdentityImageFile.MaxBytes + 1L);
        var content = new byte[length];
        await using var stream = file.OpenReadStream();
        await stream.ReadExactlyAsync(content, cancellationToken);

        return content;
    }
}