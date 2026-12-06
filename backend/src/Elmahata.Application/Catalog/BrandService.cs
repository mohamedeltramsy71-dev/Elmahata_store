using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>Adding, changing and deleting brands.</summary>
public sealed class BrandService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;

    public BrandService(IAppDbContext context, IActivityLogger activity)
    {
        _context = context;
        _activity = activity;
    }

    public async Task<Result<BrandDetails>> CreateAsync(
        CreateBrandRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, exceptId: null, cancellationToken))
        {
            return Result<BrandDetails>.Failure(BrandErrors.NameTaken);
        }

        var brand = new Brand { Name = name };

        // Two saves in one transaction, because the record needs the id of the new brand.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Brands.Add(brand);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.BrandCreated,
                brand.Id,
                oldValues: null,
                newValues: BrandSnapshot.Of(brand));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<BrandDetails>.Success(BrandDetails.Of(brand));
    }

    public async Task<Result<BrandDetails>> UpdateAsync(
        int id,
        UpdateBrandRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var brand = await FindAsync(id, cancellationToken);

        if (brand is null)
        {
            return Result<BrandDetails>.Failure(BrandErrors.NotFound);
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, id, cancellationToken))
        {
            return Result<BrandDetails>.Failure(BrandErrors.NameTaken);
        }

        var before = BrandSnapshot.Of(brand);

        brand.Name = name;

        // The request cannot arrive without a value.
        brand.IsActive = request.IsActive ?? brand.IsActive;

        var after = BrandSnapshot.Of(brand);

        if (after != before)
        {
            Record(ActivityActions.BrandUpdated, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<BrandDetails>.Success(BrandDetails.Of(brand));
    }

    /// <summary>Deletes a brand that no product has, whether the product is active or not.</summary>
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var brand = await FindAsync(id, cancellationToken);

        if (brand is null)
        {
            return Result.Failure(BrandErrors.NotFound);
        }

        if (await _context.Products.AnyAsync(product => product.BrandId == id, cancellationToken))
        {
            return Result.Failure(BrandErrors.InUse);
        }

        Record(ActivityActions.BrandDeleted, id, oldValues: BrandSnapshot.Of(brand), newValues: null);
        _context.Brands.Remove(brand);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private Task<Brand?> FindAsync(int id, CancellationToken cancellationToken) =>
        _context.Brands.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    // The database ignores the letter case.
    private Task<bool> IsNameTakenAsync(
        string name,
        int? exceptId,
        CancellationToken cancellationToken) =>
        _context.Brands.AnyAsync(
            item => item.Name == name && item.Id != exceptId,
            cancellationToken);

    private void Record(string action, int brandId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Brand,
            brandId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
