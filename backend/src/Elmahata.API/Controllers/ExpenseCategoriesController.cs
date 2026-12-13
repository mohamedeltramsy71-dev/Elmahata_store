using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExpenseCategoriesController(ExpenseCategoryService categories) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("Expenses.View")]
    public async Task<ActionResult<IReadOnlyList<ExpenseCategoryDetails>>> List(
        [FromQuery] int? branchId, [FromQuery] bool includeInactive = false, CancellationToken token = default)
    {
        var result = await categories.ListAsync(branchId, includeInactive, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Expenses.ManageCategories")]
    [Idempotent]
    public async Task<ActionResult<ExpenseCategoryDetails>> Create(CreateExpenseCategoryRequest request, CancellationToken token)
    {
        var result = await categories.CreateAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("Expenses.ManageCategories")]
    public async Task<ActionResult<ExpenseCategoryDetails>> Update(int id, UpdateExpenseCategoryRequest request, CancellationToken token)
    {
        var result = await categories.UpdateAsync(id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
