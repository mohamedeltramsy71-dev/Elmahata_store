using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Imports;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Imports;

/// <summary>Reads an uploaded file, checks it against the catalog and keeps the result as a batch that is not applied yet.</summary>
public sealed class ProductImportPreviewService
{
    private const int MaxFileNameLength = 260;

    private readonly IAppDbContext _context;
    private readonly IProductSheetReader _reader;
    private readonly IFileHasher _hasher;
    private readonly ICurrentUser _currentUser;
    private readonly StockBranchResolver _branches;

    public ProductImportPreviewService(
        IAppDbContext context,
        IProductSheetReader reader,
        IFileHasher hasher,
        ICurrentUser currentUser,
        StockBranchResolver branches)
    {
        _context = context;
        _reader = reader;
        _hasher = hasher;
        _currentUser = currentUser;
        _branches = branches;
    }

    public async Task<Result<ImportBatchDetails>> PreviewAsync(
        Stream file,
        string? fileName,
        int? branchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (_currentUser.UserId is null)
        {
            return Result<ImportBatchDetails>.Failure(ImportErrors.NoUser);
        }

        var branch = await _branches.ResolveAsync(branchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<ImportBatchDetails>.Failure(branch.Error);
        }

        var bytes = await ReadBytesAsync(file, cancellationToken);

        if (bytes is null)
        {
            return Result<ImportBatchDetails>.Failure(ImportErrors.TooLarge);
        }

        var hash = _hasher.Hash(bytes);

        var applied = await _context.ImportBatches
            .IgnoreQueryFilters()
            .AnyAsync(
                batch => batch.BranchId == branch.Value && batch.FileHash == hash && batch.Status == ImportStatus.Applied,
                cancellationToken);

        if (applied)
        {
            return Result<ImportBatchDetails>.Failure(ImportErrors.AlreadyApplied);
        }

        using var stream = new MemoryStream(bytes, writable: false);
        var read = _reader.Read(stream);

        if (read.Failure is { } problem)
        {
            return Result<ImportBatchDetails>.Failure(ImportErrors.File(problem));
        }

        var plan = await new ProductImportPlanner(_context).BuildAsync(read.Rows, read.Problems, cancellationToken);
        var document = new ImportBatchDocument(plan.Report, plan.HasErrors ? null : read.Rows);
                var batch = new ImportBatch
        {
            BranchId = branch.Value,
            Kind = ImportKind.ProductsAndOpeningStock,
            FileName = CleanName(fileName),
            FileHash = hash,
            Status = ImportStatus.Previewed,
            TotalRows = read.Rows.Count,
            ErrorRows = Math.Min(read.Rows.Count, plan.ErrorRows),
            ReportJson = JsonSerializer.Serialize(document),
        };

        batch.ValidRows = batch.TotalRows - batch.ErrorRows;
        _context.ImportBatches.Add(batch);
        await _context.SaveChangesAsync(cancellationToken);

        return Result<ImportBatchDetails>.Success(new ImportBatchDetails(ImportReader.ToItem(batch), plan.Report));
    }

    // Null when the file is bigger than the limit. The stream is never read past the limit.
    private static async Task<byte[]?> ReadBytesAsync(Stream file, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];

        while (true)
        {
            var count = await file.ReadAsync(chunk, cancellationToken);

            if (count == 0)
            {
                return buffer.ToArray();
            }

            buffer.Write(chunk, 0, count);

            if (buffer.Length > ImportLimits.MaxFileBytes)
            {
                return null;
            }
        }
    }

    private static string CleanName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            name = "products.xlsx";
        }

        return name.Length > MaxFileNameLength ? name[..MaxFileNameLength] : name;
    }
}
