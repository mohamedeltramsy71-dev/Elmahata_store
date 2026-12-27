using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Import of products and opening stock from Excel.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ImportsController : ApiControllerBase
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly IProductSheetTemplate _template;
    private readonly ImportReader _reader;
    private readonly ProductImportPreviewService _preview;
    private readonly ProductImportApplyService _apply;

    public ImportsController(IProductSheetTemplate template, ImportReader reader, ProductImportPreviewService preview, ProductImportApplyService apply)
    {
        _template = template;
        _reader = reader;
        _preview = preview;
        _apply = apply;
    }

    /// <summary>The empty Excel file with the columns the import accepts.</summary>
    [HttpGet("template")]
    [HasPermission("Imports.Run")]
    public IActionResult Template() => File(_template.Create(), ExcelContentType, "products-template.xlsx");

    [HttpGet]
    [HasPermission("Imports.Run")]
    public async Task<ActionResult<PagedResult<ImportBatchItem>>> List(
        [FromQuery] ImportListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("Imports.Run")]
    public async Task<ActionResult<ImportBatchDetails>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    /// <summary>Checks the file and keeps the result. Nothing in the catalog or the stock changes.</summary>
    [HttpPost("preview")]
    [HasPermission("Imports.Run")]
    [Idempotent]
    [RequestSizeLimit(8 * 1024 * 1024 + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = 8 * 1024 * 1024)]
    public async Task<ActionResult<ImportBatchDetails>> Preview(
        IFormFile? file,
        [FromForm] int? branchId,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return Error.Validation("ارفع ملف Excel.", ErrorCodes.FileNotExcel).ToResponse();
        }

        await using var stream = file.OpenReadStream();
        var result = await _preview.PreviewAsync(stream, file.FileName, branchId, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    /// <summary>
    /// Applies a previewed file: creates the products and variants and brings in the opening stock.
    /// Names that do not exist yet are created only when createMissing is true.
    /// </summary>
    [HttpPost("{id:long}/apply")]
    [HasPermission("Imports.Run")]
    [Idempotent]
    public async Task<ActionResult<ImportApplyResult>> Apply(
        long id,
        [FromQuery] bool createMissing,
        CancellationToken cancellationToken)
    {
        var result = await _apply.ApplyAsync(id, createMissing, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
