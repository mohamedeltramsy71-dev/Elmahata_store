using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Branches;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>The branches of the shop. A branch is deactivated rather than deleted.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BranchesController : ApiControllerBase
{
    private readonly BranchService _branches;
    private readonly BranchReader _reader;

    public BranchesController(BranchService branches, BranchReader reader)
    {
        _branches = branches;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<IReadOnlyList<BranchDetails>>> List(
        CancellationToken cancellationToken) =>
        Ok(await _reader.ListAsync(cancellationToken));

    [HttpGet("{id:int}")]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<BranchDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<BranchDetails>> Create(
        CreateBranchRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _branches.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        return CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value);
    }

    [HttpPut("{id:int}")]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<BranchDetails>> Update(
        int id,
        UpdateBranchRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _branches.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
