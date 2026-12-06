using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>
/// Adding and switching off the codes of variants. A code is never deleted and never given to
/// another variant, so the scanner always reaches the same one.
/// </summary>
public sealed class ProductCodeService
{
    private const string InternalPrefix = "EK";
    private const long LastInternalNumber = 99_999_999;
    private const int MaxInternalAttempts = 20;

    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly IDocumentNumberService _numbers;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public ProductCodeService(
        IAppDbContext context,
        IActivityLogger activity,
        IDocumentNumberService numbers,
        IClock clock,
        ICurrentUser currentUser)
    {
        _context = context;
        _activity = activity;
        _numbers = numbers;
        _clock = clock;
        _currentUser = currentUser;
    }

    /// <summary>
    /// Adds a code to a variant. The first active code, or one asked to be primary, becomes the
    /// primary code and the one that was primary stops being so.
    /// </summary>
    public async Task<Result<ProductCodeDetails>> AddAsync(
        int variantId,
        AddProductCodeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var codeType = request.CodeType ?? ProductCodeType.Barcode;

        if (!Enum.IsDefined(codeType))
        {
            return Result<ProductCodeDetails>.Failure(ProductCodeErrors.InvalidType);
        }

        if (!await _context.ProductVariants.AnyAsync(variant => variant.Id == variantId, cancellationToken))
        {
            return Result<ProductCodeDetails>.Failure(ProductErrors.VariantNotFound);
        }

        var text = request.Code?.Trim();
        var generate = string.IsNullOrEmpty(text);

        if (!generate && await IsTakenAsync(text!, cancellationToken))
        {
            return Result<ProductCodeDetails>.Failure(ProductCodeErrors.Taken);
        }

        ProductCode code;

        // The number, the old primary code and the new one are saved in one transaction.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            if (generate)
            {
                text = await NextInternalCodeAsync(cancellationToken);
            }

            var active = await _context.ProductCodes
                .Where(item => item.VariantId == variantId && item.IsActive)
                .ToListAsync(cancellationToken);
            var primary = active.FirstOrDefault(item => item.IsPrimary);

            // Only one active primary code may exist at any moment, so the old one is saved first.
            if (primary is not null && request.IsPrimary)
            {
                var before = ProductCodeSnapshot.Of(primary);
                primary.IsPrimary = false;
                Record(ActivityActions.ProductCodeUpdated, primary.Id, before, ProductCodeSnapshot.Of(primary));
                await _context.SaveChangesAsync(cancellationToken);
            }

            code = new ProductCode
            {
                VariantId = variantId,
                Code = text!,
                CodeType = codeType,
                IsPrimary = request.IsPrimary || primary is null,
                IsActive = true,
                CreatedAtUtc = _clock.UtcNow,
                CreatedById = _currentUser.UserId,
            };
            _context.ProductCodes.Add(code);
            await _context.SaveChangesAsync(cancellationToken);
            Record(ActivityActions.ProductCodeAdded, code.Id, oldValues: null, ProductCodeSnapshot.Of(code));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<ProductCodeDetails>.Success(ProductCodeDetails.Of(code));
    }

    /// <summary>Switches a code off. When it was the primary code the oldest other active code takes its place.</summary>
    public async Task<Result<ProductCodeDetails>> DeactivateAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var code = await _context.ProductCodes
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (code is null)
        {
            return Result<ProductCodeDetails>.Failure(ProductCodeErrors.NotFound);
        }

        // Switching off what is already off changes nothing.
        if (!code.IsActive)
        {
            return Result<ProductCodeDetails>.Success(ProductCodeDetails.Of(code));
        }

        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            var before = ProductCodeSnapshot.Of(code);
            var wasPrimary = code.IsPrimary;

            code.IsActive = false;
            code.IsPrimary = false;
            Record(ActivityActions.ProductCodeDeactivated, code.Id, before, ProductCodeSnapshot.Of(code));
            await _context.SaveChangesAsync(cancellationToken);

            if (wasPrimary)
            {
                var next = await _context.ProductCodes
                    .Where(item => item.VariantId == code.VariantId && item.IsActive)
                    .OrderBy(item => item.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                if (next is not null)
                {
                    var nextBefore = ProductCodeSnapshot.Of(next);
                    next.IsPrimary = true;
                    Record(ActivityActions.ProductCodeUpdated, next.Id, nextBefore, ProductCodeSnapshot.Of(next));
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return Result<ProductCodeDetails>.Success(ProductCodeDetails.Of(code));
    }

    // Inactive codes count too.
    private Task<bool> IsTakenAsync(string code, CancellationToken cancellationToken) =>
        _context.ProductCodes.AnyAsync(item => item.Code == code, cancellationToken);

    // One sequence serves the whole shop, because a code is unique in every branch.
    // A number that a typed code already uses is skipped.
    private async Task<string> NextInternalCodeAsync(CancellationToken cancellationToken)
    {
        var branchId = await _context.Branches
            .Where(branch => branch.IsMain)
            .Select(branch => branch.Id)
            .SingleAsync(cancellationToken);

        for (var attempt = 0; attempt < MaxInternalAttempts; attempt++)
        {
            var number = await _numbers.NextAsync(branchId, DocumentType.ProductCode, cancellationToken);

            if (number.Number > LastInternalNumber)
            {
                throw new InvalidOperationException("The internal product codes are used up.");
            }

            var code = InternalPrefix + number.Number.ToString("D8", CultureInfo.InvariantCulture);

            if (!await IsTakenAsync(code, cancellationToken))
            {
                return code;
            }
        }

        throw new InvalidOperationException("No free internal product code was found.");
    }

    private void Record(string action, int id, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.ProductCode,
            id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
