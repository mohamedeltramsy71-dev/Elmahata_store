using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Suppliers;

/// <summary>Reads suppliers, balances, and owner-only decrypted identity records.</summary>
public sealed class SupplierReader
{
    private readonly IAppDbContext _context;
    private readonly IPiiProtector _pii;
    private readonly IActivityLogger _activity;

    public SupplierReader(
        IAppDbContext context,
        IPiiProtector pii,
        IActivityLogger activity)
    {
        _context = context;
        _pii = pii;
        _activity = activity;
    }

    public async Task<PagedResult<SupplierSummary>> ListAsync(
        SupplierListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var suppliers = _context.Suppliers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            suppliers = suppliers.Where(supplier =>
                supplier.Name.Contains(search)
                || (supplier.Phone != null && supplier.Phone.Contains(search)));
        }

        if (query.Kind.HasValue)
        {
            suppliers = suppliers.Where(supplier => supplier.Kind == query.Kind.Value);
        }

        if (query.IsActive.HasValue)
        {
            suppliers = suppliers.Where(supplier => supplier.IsActive == query.IsActive.Value);
        }

        var totalCount = await suppliers.CountAsync(cancellationToken);

        var branchId = query.BranchId;
        var rows = await suppliers
            .OrderBy(supplier => supplier.Name)
            .ThenBy(supplier => supplier.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(supplier => new
            {
                supplier.Id,
                supplier.Kind,
                supplier.Name,
                supplier.Phone,
                supplier.IsActive,
                NationalIdLast4 = supplier.Identity != null ? supplier.Identity.NationalIdLast4 : null,
                Balance = supplier.BranchBalances
                    .Where(balance => branchId == null || balance.BranchId == branchId)
                    .Sum(balance => (decimal?)balance.Balance) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(row => new SupplierSummary(
                row.Id,
                row.Kind,
                row.Name,
                row.Phone,
                row.IsActive,
                row.NationalIdLast4 is null ? null : EgyptianNationalId.MaskFromLast4(row.NationalIdLast4),
                row.Balance))
            .ToList();

        return new PagedResult<SupplierSummary>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<SupplierDetails>> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var row = await _context.Suppliers
            .AsNoTracking()
            .Where(supplier => supplier.Id == id)
            .Select(supplier => new
            {
                supplier.Id,
                supplier.Kind,
                supplier.Name,
                supplier.Phone,
                supplier.Address,
                supplier.Notes,
                supplier.IsActive,
                NationalIdLast4 = supplier.Identity != null ? supplier.Identity.NationalIdLast4 : null,
                HasFrontImage = supplier.Identity != null && supplier.Identity.FrontImageEncrypted != null,
                HasBackImage = supplier.Identity != null && supplier.Identity.BackImageEncrypted != null,
                BranchBalances = supplier.BranchBalances
                    .OrderBy(balance => balance.BranchId)
                    .Select(balance => new SupplierBranchBalanceItem(
                        balance.BranchId,
                        balance.Branch.Name,
                        balance.Balance,
                        balance.UpdatedAtUtc))
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return Result<SupplierDetails>.Failure(SupplierErrors.NotFound);
        }

        var totalBalance = row.BranchBalances.Sum(item => item.Balance);

        return Result<SupplierDetails>.Success(new SupplierDetails(
            row.Id,
            row.Kind,
            row.Name,
            row.Phone,
            row.Address,
            row.Notes,
            row.IsActive,
            row.NationalIdLast4 is null ? null : EgyptianNationalId.MaskFromLast4(row.NationalIdLast4),
            row.HasFrontImage,
            row.HasBackImage,
            totalBalance,
            row.BranchBalances));
    }

    public async Task<Result<SupplierIdentityDetails>> GetIdentityAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var supplier = await _context.Suppliers
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.Kind,
                NationalIdEncrypted = item.Identity != null ? item.Identity.NationalIdEncrypted : null,
                HasFrontImage = item.Identity != null && item.Identity.FrontImageEncrypted != null,
                HasBackImage = item.Identity != null && item.Identity.BackImageEncrypted != null,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return Result<SupplierIdentityDetails>.Failure(SupplierErrors.NotFound);
        }

        if (supplier.Kind != SupplierKind.Individual || supplier.NationalIdEncrypted is null)
        {
            return Result<SupplierIdentityDetails>.Failure(SupplierErrors.NotIndividual);
        }

        var nationalId = _pii.UnprotectText(supplier.NationalIdEncrypted);

        RecordIdentityViewed(id, "NationalId");
        await _context.SaveChangesAsync(cancellationToken);

        return Result<SupplierIdentityDetails>.Success(new SupplierIdentityDetails(
            supplier.Id,
            nationalId,
            supplier.HasFrontImage,
            supplier.HasBackImage));
    }

    public async Task<Result<SupplierIdentityImageContent>> GetIdentityImageAsync(
        int id,
        IdentityImageSide side,
        CancellationToken cancellationToken = default)
    {
        var supplier = await _context.Suppliers
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.Kind,
                Encrypted = side == IdentityImageSide.Front
                    ? (item.Identity != null ? item.Identity.FrontImageEncrypted : null)
                    : (item.Identity != null ? item.Identity.BackImageEncrypted : null),
                ContentType = side == IdentityImageSide.Front
                    ? (item.Identity != null ? item.Identity.FrontImageContentType : null)
                    : (item.Identity != null ? item.Identity.BackImageContentType : null),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return Result<SupplierIdentityImageContent>.Failure(SupplierErrors.NotFound);
        }

        if (supplier.Kind != SupplierKind.Individual)
        {
            return Result<SupplierIdentityImageContent>.Failure(SupplierErrors.NotIndividual);
        }

        if (supplier.Encrypted is null || supplier.ContentType is null)
        {
            return Result<SupplierIdentityImageContent>.Failure(SupplierErrors.IdentityImageNotFound);
        }

        var plaintext = _pii.UnprotectBytes(supplier.Encrypted);

        RecordIdentityViewed(id, side == IdentityImageSide.Front ? "FrontImage" : "BackImage");
        await _context.SaveChangesAsync(cancellationToken);

        return Result<SupplierIdentityImageContent>.Success(
            new SupplierIdentityImageContent(plaintext, supplier.ContentType));
    }

    private void RecordIdentityViewed(int supplierId, string target) =>
        _activity.Add(new ActivityEntry(
            ActivityActions.SupplierIdentityViewed,
            ActivityEntityTypes.Supplier,
            supplierId.ToString(CultureInfo.InvariantCulture))
        {
            NewValues = new { Target = target },
        });
}