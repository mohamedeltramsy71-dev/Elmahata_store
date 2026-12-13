using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExpensesController(ExpenseService expenses, ExpenseReader reader) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("Expenses.View")]
    public async Task<ActionResult<ExpenseReport>> List([FromQuery] ExpenseListQuery query, CancellationToken token)
    {
        var result = await reader.ListAsync(query, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Expenses.Create")]
    [Idempotent]
    public async Task<ActionResult<PostedExpense>> Create(CreateExpenseRequest request, CancellationToken token)
    {
        var result = await expenses.CreateAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/reverse")]
    [HasPermission("Expenses.Reverse")]
    [Idempotent]
    public async Task<ActionResult<PostedExpense>> Reverse(long id, ReverseExpenseRequest request, CancellationToken token)
    {
        var result = await expenses.ReverseAsync(id, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }
}
