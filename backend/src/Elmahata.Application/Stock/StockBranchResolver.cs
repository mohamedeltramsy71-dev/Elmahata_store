using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// The branch a stock request is about. Someone who works in one branch only gets that branch,
/// and someone who works in every branch names it, or gets their own or else the main branch.
/// </summary>
public sealed class StockBranchResolver
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUser _currentUser;

    public StockBranchResolver(IAppDbContext context, ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<int>> ResolveAsync(int? requested, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.HasAllBranchAccess)
        {
            if (_currentUser.BranchId is not { } own)
            {
                return Result<int>.Failure(StockErrors.NoBranch);
            }

            return requested is { } other && other != own
                ? Result<int>.Failure(StockErrors.OtherBranch)
                : Result<int>.Success(own);
        }

        var branchId = requested ?? _currentUser.BranchId;

        branchId ??= await _context.Branches
            .Where(branch => branch.IsMain)
            .Select(branch => (int?)branch.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (branchId is not { } id
            || !await _context.Branches.AnyAsync(branch => branch.Id == id, cancellationToken))
        {
            return Result<int>.Failure(StockErrors.BranchNotFound);
        }

        return Result<int>.Success(id);
    }
}
