using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Branches;

public sealed class BranchReader
{
    private readonly IAppDbContext _context;

    public BranchReader(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>Every branch: the main one first, then the others by name.</summary>
    public async Task<IReadOnlyList<BranchDetails>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await _context.Branches
            .AsNoTracking()
            .OrderByDescending(branch => branch.IsMain)
            .ThenBy(branch => branch.Name)
            .Select(branch => new BranchDetails(
                branch.Id,
                branch.Name,
                branch.Address,
                branch.Phone,
                branch.IsMain,
                branch.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<Result<BranchDetails>> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var branch = await _context.Branches
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new BranchDetails(
                item.Id,
                item.Name,
                item.Address,
                item.Phone,
                item.IsMain,
                item.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

        return branch is null
            ? Result<BranchDetails>.Failure(BranchErrors.NotFound)
            : Result<BranchDetails>.Success(branch);
    }
}
