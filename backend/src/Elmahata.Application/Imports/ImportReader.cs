using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Imports;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Imports;

/// <summary>Reads the batches of the branch the user works in.</summary>
public sealed class ImportReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;

    public ImportReader(IAppDbContext context, StockBranchResolver branches)
    {
        _context = context;
        _branches = branches;
    }

    internal static ImportBatchItem ToItem(ImportBatch batch) => new(
        batch.Id,
        batch.BranchId,
        batch.FileName,
        batch.Status,
        batch.TotalRows,
        batch.ValidRows,
        batch.ErrorRows,
        batch.AppliedAtUtc,
        batch.AppliedById);

    public async Task<Result<PagedResult<ImportBatchItem>>> ListAsync(
        ImportListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branch = await _branches.ResolveAsync(query.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<PagedResult<ImportBatchItem>>.Failure(branch.Error);
        }

        var batches = _context.ImportBatches
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(batch => batch.BranchId == branch.Value);

        if (query.Status is { } status)
        {
            batches = batches.Where(batch => batch.Status == status);
        }

        var total = await batches.CountAsync(cancellationToken);
        var page = await batches
            .OrderByDescending(batch => batch.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(batch => new ImportBatchItem(
                batch.Id,
                batch.BranchId,
                batch.FileName,
                batch.Status,
                batch.TotalRows,
                batch.ValidRows,
                batch.ErrorRows,
                batch.AppliedAtUtc,
                batch.AppliedById))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<ImportBatchItem>>.Success(new PagedResult<ImportBatchItem>(page, query.Page, query.PageSize, total));
    }

    public async Task<Result<ImportBatchDetails>> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var batch = await _context.ImportBatches
            .AsNoTracking()
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (batch is null)
        {
            return Result<ImportBatchDetails>.Failure(ImportErrors.NotFound);
        }

        // A batch of another branch looks the same as a missing one.
        var branch = await _branches.ResolveAsync(batch.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<ImportBatchDetails>.Failure(ImportErrors.NotFound);
        }

        var document = batch.ReportJson is null ? null : JsonSerializer.Deserialize<ImportBatchDocument>(batch.ReportJson);

        return Result<ImportBatchDetails>.Success(new ImportBatchDetails(ToItem(batch), document?.Report ?? ImportReport.Empty));
    }
}
