using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Suppliers;

/// <summary>Creates, updates, deletes suppliers and manages encrypted ID card images.</summary>
public sealed class SupplierService
{
    private readonly IAppDbContext _context;
    private readonly IPiiProtector _pii;
    private readonly IActivityLogger _activity;

    public SupplierService(
        IAppDbContext context,
        IPiiProtector pii,
        IActivityLogger activity)
    {
        _context = context;
        _pii = pii;
        _activity = activity;
    }

    public async Task<Result<SupplierDetails>> CreateAsync(
        CreateSupplierRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name.Trim();
        var phone = NormalizeOptional(request.Phone);
        var address = NormalizeOptional(request.Address);
        var notes = NormalizeOptional(request.Notes);

        SupplierIdentity? identity = null;

        if (request.Kind == SupplierKind.Company)
        {
            if (await IsCompanyNameTakenAsync(name, exceptId: null, cancellationToken))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NameTaken);
            }
        }
        else
        {
            if (phone is null)
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.PhoneRequired);
            }

            if (await IsIndividualPhoneTakenAsync(phone, exceptId: null, cancellationToken))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.PhoneTaken);
            }

            if (string.IsNullOrWhiteSpace(request.NationalId))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NationalIdRequired);
            }

            var normalizedNationalId = EgyptianNationalId.Normalize(request.NationalId);
            if (!EgyptianNationalId.IsValid(normalizedNationalId))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NationalIdInvalid);
            }

            var hash = _pii.ComputeLookupHash(normalizedNationalId);
            if (await IsNationalIdHashTakenAsync(hash, exceptSupplierId: null, cancellationToken))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NationalIdTaken);
            }

            identity = new SupplierIdentity
            {
                NationalIdEncrypted = _pii.ProtectText(normalizedNationalId),
                NationalIdHash = hash,
                NationalIdLast4 = EgyptianNationalId.GetLast4(normalizedNationalId),
            };
        }

        var supplier = new Supplier
        {
            Kind = request.Kind,
            Name = name,
            Phone = phone,
            Address = address,
            Notes = notes,
            Identity = identity,
        };

        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Suppliers.Add(supplier);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.SupplierCreated,
                supplier.Id,
                oldValues: null,
                newValues: SupplierSnapshot.Of(supplier));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<SupplierDetails>.Success(new SupplierDetails(
            supplier.Id,
            supplier.Kind,
            supplier.Name,
            supplier.Phone,
            supplier.Address,
            supplier.Notes,
            supplier.IsActive,
            identity is null ? null : EgyptianNationalId.MaskFromLast4(identity.NationalIdLast4),
            HasFrontImage: false,
            HasBackImage: false,
            TotalBalance: 0m,
            BranchBalances: []));
    }

    public async Task<Result<SupplierDetails>> UpdateAsync(
        int id,
        UpdateSupplierRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var supplier = await _context.Suppliers
            .Include(item => item.Identity)
            .Include(item => item.BranchBalances)
            .ThenInclude(balance => balance.Branch)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (supplier is null)
        {
            return Result<SupplierDetails>.Failure(SupplierErrors.NotFound);
        }

        var name = request.Name.Trim();
        var phone = NormalizeOptional(request.Phone);
        var address = NormalizeOptional(request.Address);
        var notes = NormalizeOptional(request.Notes);
        var isActive = request.IsActive ?? supplier.IsActive;

        if (supplier.Kind == SupplierKind.Company)
        {
            if (await IsCompanyNameTakenAsync(name, exceptId: id, cancellationToken))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NameTaken);
            }
        }
        else
        {
            if (phone is null)
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.PhoneRequired);
            }

            if (await IsIndividualPhoneTakenAsync(phone, exceptId: id, cancellationToken))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.PhoneTaken);
            }
        }

        var before = SupplierSnapshot.Of(supplier);

        if (supplier.Kind == SupplierKind.Individual && !string.IsNullOrWhiteSpace(request.NationalId))
        {
            var normalizedNationalId = EgyptianNationalId.Normalize(request.NationalId);
            if (!EgyptianNationalId.IsValid(normalizedNationalId))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NationalIdInvalid);
            }

            var hash = _pii.ComputeLookupHash(normalizedNationalId);
            if (await IsNationalIdHashTakenAsync(hash, exceptSupplierId: id, cancellationToken))
            {
                return Result<SupplierDetails>.Failure(SupplierErrors.NationalIdTaken);
            }

            supplier.Identity ??= new SupplierIdentity { SupplierId = supplier.Id };
            supplier.Identity.NationalIdEncrypted = _pii.ProtectText(normalizedNationalId);
            supplier.Identity.NationalIdHash = hash;
            supplier.Identity.NationalIdLast4 = EgyptianNationalId.GetLast4(normalizedNationalId);
        }

        supplier.Name = name;
        supplier.Phone = phone;
        supplier.Address = address;
        supplier.Notes = notes;
        supplier.IsActive = isActive;

        var after = SupplierSnapshot.Of(supplier);

        if (after != before)
        {
            Record(ActivityActions.SupplierUpdated, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var balances = supplier.BranchBalances
            .OrderBy(balance => balance.BranchId)
            .Select(balance => new SupplierBranchBalanceItem(
                balance.BranchId,
                balance.Branch.Name,
                balance.Balance,
                balance.UpdatedAtUtc))
            .ToList();

        return Result<SupplierDetails>.Success(new SupplierDetails(
            supplier.Id,
            supplier.Kind,
            supplier.Name,
            supplier.Phone,
            supplier.Address,
            supplier.Notes,
            supplier.IsActive,
            supplier.Identity is null ? null : EgyptianNationalId.MaskFromLast4(supplier.Identity.NationalIdLast4),
            supplier.Identity?.FrontImageEncrypted is not null,
            supplier.Identity?.BackImageEncrypted is not null,
            balances.Sum(item => item.Balance),
            balances));
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var supplier = await _context.Suppliers
            .Include(item => item.Identity)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (supplier is null)
        {
            return Result.Failure(SupplierErrors.NotFound);
        }

        var inUse = await _context.PurchaseInvoices.IgnoreQueryFilters().AnyAsync(x => x.SupplierId == id, cancellationToken)
            || await _context.PurchaseReturns.IgnoreQueryFilters().AnyAsync(x => x.SupplierId == id, cancellationToken)
            || await _context.SupplierPayments.IgnoreQueryFilters().AnyAsync(x => x.SupplierId == id, cancellationToken)
            || await _context.SupplierEntries.IgnoreQueryFilters().AnyAsync(x => x.SupplierId == id, cancellationToken)
            || await _context.SupplierBranchBalances.IgnoreQueryFilters().AnyAsync(x => x.SupplierId == id && x.Balance != 0m, cancellationToken);

        if (inUse)
        {
            return Result.Failure(SupplierErrors.InUse);
        }

        Record(ActivityActions.SupplierDeleted, id, oldValues: SupplierSnapshot.Of(supplier), newValues: null);
        _context.Suppliers.Remove(supplier);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> SetIdentityImageAsync(
        int id,
        IdentityImageSide side,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length > SupplierIdentityImageFile.MaxBytes)
        {
            return Result.Failure(SupplierErrors.IdentityImageTooLarge);
        }

        var contentType = SupplierIdentityImageFile.DetectContentType(content);
        if (contentType is null)
        {
            return Result.Failure(SupplierErrors.IdentityImageInvalid);
        }

        var supplier = await _context.Suppliers
            .Include(item => item.Identity)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (supplier is null)
        {
            return Result.Failure(SupplierErrors.NotFound);
        }

        if (supplier.Kind != SupplierKind.Individual || supplier.Identity is null)
        {
            return Result.Failure(SupplierErrors.NotIndividual);
        }

        var encrypted = _pii.ProtectBytes(content);

        if (side == IdentityImageSide.Front)
        {
            supplier.Identity.FrontImageEncrypted = encrypted;
            supplier.Identity.FrontImageContentType = contentType;
        }
        else
        {
            supplier.Identity.BackImageEncrypted = encrypted;
            supplier.Identity.BackImageContentType = contentType;
        }

        Record(
            ActivityActions.SupplierIdentityImageUpdated,
            id,
            oldValues: null,
            newValues: new { Side = side.ToString(), ContentType = contentType, Bytes = content.Length });

        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RemoveIdentityImageAsync(
        int id,
        IdentityImageSide side,
        CancellationToken cancellationToken = default)
    {
        var supplier = await _context.Suppliers
            .Include(item => item.Identity)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (supplier is null)
        {
            return Result.Failure(SupplierErrors.NotFound);
        }

        if (supplier.Kind != SupplierKind.Individual || supplier.Identity is null)
        {
            return Result.Failure(SupplierErrors.NotIndividual);
        }

        bool hadImage;
        if (side == IdentityImageSide.Front)
        {
            hadImage = supplier.Identity.FrontImageEncrypted is not null;
            supplier.Identity.FrontImageEncrypted = null;
            supplier.Identity.FrontImageContentType = null;
        }
        else
        {
            hadImage = supplier.Identity.BackImageEncrypted is not null;
            supplier.Identity.BackImageEncrypted = null;
            supplier.Identity.BackImageContentType = null;
        }

        if (hadImage)
        {
            Record(
                ActivityActions.SupplierIdentityImageRemoved,
                id,
                oldValues: new { Side = side.ToString() },
                newValues: null);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Task<bool> IsCompanyNameTakenAsync(string name, int? exceptId, CancellationToken cancellationToken) =>
        _context.Suppliers.AnyAsync(
            item => item.Kind == SupplierKind.Company && item.Name == name && item.Id != exceptId,
            cancellationToken);

    private Task<bool> IsIndividualPhoneTakenAsync(string phone, int? exceptId, CancellationToken cancellationToken) =>
        _context.Suppliers.AnyAsync(
            item => item.Kind == SupplierKind.Individual && item.Phone == phone && item.Id != exceptId,
            cancellationToken);

    private Task<bool> IsNationalIdHashTakenAsync(string hash, int? exceptSupplierId, CancellationToken cancellationToken) =>
        _context.SupplierIdentities.IgnoreQueryFilters().AnyAsync(
            item => item.NationalIdHash == hash && item.SupplierId != exceptSupplierId,
            cancellationToken);

    private void Record(string action, int supplierId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Supplier,
            supplierId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}