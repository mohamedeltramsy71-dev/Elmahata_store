using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Application.Printing;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;


namespace Elmahata.Application.Branches;

/// <summary>
/// Adding and changing branches. Branches are never deleted, only deactivated,
/// and the main branch stays the main branch.
/// </summary>
public sealed class BranchService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly BranchReader _reader;

    public BranchService(IAppDbContext context, IActivityLogger activity, BranchReader reader)
    {
        _context = context;
        _activity = activity;
        _reader = reader;
    }

    /// <summary>
    /// Adds a branch with its print templates and document numbering. It has no settings
    /// of its own, so the general settings apply to it.
    /// </summary>
    public async Task<Result<BranchDetails>> CreateAsync(
        CreateBranchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, exceptBranchId: null, cancellationToken))
        {
            return Result<BranchDetails>.Failure(BranchErrors.NameTaken);
        }

        var branch = new Branch { Name = name, Address = request.Address, Phone = request.Phone };

        // Two saves in one transaction, because the record needs the id of the new branch.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Branches.Add(branch);
            AddInitialData(branch);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.BranchCreated,
                branch.Id,
                oldValues: null,
                newValues: BranchSnapshot.Of(branch));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await _reader.GetAsync(branch.Id, cancellationToken);
    }

    public async Task<Result<BranchDetails>> UpdateAsync(
        int id,
        UpdateBranchRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var branch = await _context.Branches
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (branch is null)
        {
            return Result<BranchDetails>.Failure(BranchErrors.NotFound);
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, id, cancellationToken))
        {
            return Result<BranchDetails>.Failure(BranchErrors.NameTaken);
        }

        // The request cannot arrive without a value.
        var isActive = request.IsActive ?? branch.IsActive;

        if (branch.IsActive && !isActive)
        {
            var error = await CheckCanDeactivateAsync(branch, cancellationToken);

            if (error is not null)
            {
                return Result<BranchDetails>.Failure(error);
            }
        }

        var before = BranchSnapshot.Of(branch);

        branch.Name = name;
        branch.Address = request.Address;
        branch.Phone = request.Phone;
        branch.IsActive = isActive;

        var after = BranchSnapshot.Of(branch);

        if (after != before)
        {
            Record(ActivityActions.BranchUpdated, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return await _reader.GetAsync(id, cancellationToken);
    }

    // The data is linked to the branch itself, because the branch has no id before it is saved.
    private void AddInitialData(Branch branch)
    {
        _context.ExpenseCategories.AddRange(DefaultExpenseCategories.Create(branch));

        foreach (var profile in DefaultPrintProfiles.Create(branch.Id))
        {
            profile.Branch = branch;
            _context.PrintProfiles.Add(profile);
        }

        foreach (var sequence in DefaultDocumentSequences.Create(branch.Id))
        {
            sequence.Branch = branch;
            _context.DocumentSequences.Add(sequence);
        }
    }

    private async Task<Error?> CheckCanDeactivateAsync(
        Branch branch,
        CancellationToken cancellationToken)
    {
        if (branch.IsMain)
        {
            return BranchErrors.MainBranchProtected;
        }

        if (await _context.Users.AnyAsync(
            user => user.BranchId == branch.Id && user.IsActive,
            cancellationToken))
        {
            return BranchErrors.HasActiveUsers;
        }

        // Staff see only their own branch, so the filter is set aside to see this one.
        var hasOpenShift = await _context.Shifts
            .IgnoreQueryFilters()
            .AnyAsync(
                shift => shift.BranchId == branch.Id && shift.Status == ShiftStatus.Open,
                cancellationToken);

        return hasOpenShift ? BranchErrors.HasOpenShift : null;
    }

    // The database ignores the letter case.
    private Task<bool> IsNameTakenAsync(
        string name,
        int? exceptBranchId,
        CancellationToken cancellationToken) =>
        _context.Branches.AnyAsync(
            branch => branch.Name == name && branch.Id != exceptBranchId,
            cancellationToken);

    private void Record(string action, int branchId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Branch,
            branchId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
