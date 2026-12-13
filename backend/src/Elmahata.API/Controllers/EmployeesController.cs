using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class EmployeesController(EmployeeService employees, EmployeeAdvanceService advances,
    EmployeeStatementService statements) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("Employees.View")]
    public async Task<ActionResult<IReadOnlyList<EmployeeDetails>>> List([FromQuery] int? branchId, CancellationToken token)
    {
        var result = await employees.ListAsync(branchId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Employees.Create")]
    [Idempotent]
    public async Task<ActionResult<EmployeeDetails>> Create(CreateEmployeeRequest request, CancellationToken token)
    {
        var result = await employees.CreateAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/statement")]
    [HasPermission("Payroll.View")]
    public async Task<ActionResult<EmployeeStatement>> Statement(int id, CancellationToken token)
    {
        var result = await statements.GetAsync(id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/salary-terms")]
    [HasPermission("Payroll.View")]
    public async Task<ActionResult<IReadOnlyList<SalaryTermDetails>>> Terms(int id, CancellationToken token)
    {
        var result = await employees.TermsAsync(id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/salary-terms")]
    [HasPermission("Employees.ManageSalary")]
    [Idempotent]
    public async Task<ActionResult<SalaryTermDetails>> AddTerms(int id, SalaryTermRequest request, CancellationToken token)
    {
        var result = await employees.AddTermsAsync(id, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/advances")]
    [HasPermission("Payroll.View")]
    public async Task<ActionResult<IReadOnlyList<EmployeeAdvanceDetails>>> ListAdvances(int id, CancellationToken token)
    {
        var result = await advances.ListAsync(id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/advances")]
    [HasPermission("Employees.Advance")]
    [Idempotent]
    public async Task<ActionResult<EmployeeAdvanceDetails>> CreateAdvance(int id, CreateEmployeeAdvanceRequest request,
        CancellationToken token)
    {
        var result = await advances.CreateAsync(id, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/advances/{advanceId:long}/reverse")]
    [HasPermission("Employees.ReverseAdvance")]
    [Idempotent]
    public async Task<ActionResult<AdvanceReversalReceipt>> ReverseAdvance(int id, long advanceId,
        ReverseEmployeeAdvanceRequest request, CancellationToken token)
    {
        var result = await advances.ReverseAsync(id, advanceId, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }
}
