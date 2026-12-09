using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Imports;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Import of products and opening stock from Excel.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ImportsController : ApiControllerBase
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly IProductSheetTemplate _template;

    public ImportsController(IProductSheetTemplate template)
    {
        _template = template;
    }

    /// <summary>The empty Excel file with the columns the import accepts.</summary>
    [HttpGet("template")]
    [HasPermission("Imports.Run")]
    public IActionResult Template() => File(_template.Create(), ExcelContentType, "products-template.xlsx");
}
