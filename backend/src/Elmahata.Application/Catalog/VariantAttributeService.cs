using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>
/// Adding and changing attributes and their values. Neither is ever deleted, only deactivated,
/// and deactivating one leaves the variants that already use it as they are.
/// </summary>
public sealed class VariantAttributeService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly VariantAttributeReader _reader;
    private readonly VariantNamer _namer;

    public VariantAttributeService(
        IAppDbContext context,
        IActivityLogger activity,
        VariantAttributeReader reader,
        VariantNamer namer)
    {
        _context = context;
        _activity = activity;
        _reader = reader;
        _namer = namer;
    }

    public async Task<Result<VariantAttributeDetails>> CreateAsync(
        CreateVariantAttributeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, exceptId: null, cancellationToken))
        {
            return Result<VariantAttributeDetails>.Failure(VariantAttributeErrors.NameTaken);
        }

        var attribute = new VariantAttribute { Name = name, DisplayOrder = request.DisplayOrder };

        // Two saves in one transaction, because the record needs the new id.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.VariantAttributes.Add(attribute);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.VariantAttributeCreated,
                ActivityEntityTypes.VariantAttribute,
                attribute.Id,
                oldValues: null,
                newValues: VariantAttributeSnapshot.Of(attribute));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<VariantAttributeDetails>.Success(VariantAttributeDetails.Of(attribute, []));
    }

    public async Task<Result<VariantAttributeDetails>> UpdateAsync(
        int id,
        UpdateVariantAttributeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var attribute = await _context.VariantAttributes
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (attribute is null)
        {
            return Result<VariantAttributeDetails>.Failure(VariantAttributeErrors.NotFound);
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, id, cancellationToken))
        {
            return Result<VariantAttributeDetails>.Failure(VariantAttributeErrors.NameTaken);
        }

        var before = VariantAttributeSnapshot.Of(attribute);

        attribute.Name = name;
        attribute.DisplayOrder = request.DisplayOrder;

        // The request cannot arrive without a value.
        attribute.IsActive = request.IsActive ?? attribute.IsActive;

        var after = VariantAttributeSnapshot.Of(attribute);

        if (after != before)
        {
            Record(
                ActivityActions.VariantAttributeUpdated,
                ActivityEntityTypes.VariantAttribute,
                id,
                before,
                after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        var values = await _reader.ValuesAsync([id], cancellationToken);

        return Result<VariantAttributeDetails>.Success(
            VariantAttributeDetails.Of(attribute, values[id].ToList()));
    }

    public async Task<Result<VariantAttributeValueDetails>> AddValueAsync(
        int attributeId,
        CreateVariantAttributeValueRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!await _context.VariantAttributes.AnyAsync(item => item.Id == attributeId, cancellationToken))
        {
            return Result<VariantAttributeValueDetails>.Failure(VariantAttributeErrors.NotFound);
        }

        var text = request.Value.Trim();

        if (await IsValueTakenAsync(attributeId, text, exceptId: null, cancellationToken))
        {
            return Result<VariantAttributeValueDetails>.Failure(VariantAttributeErrors.ValueTaken);
        }

        var value = new VariantAttributeValue
        {
            AttributeId = attributeId,
            Value = text,
            SearchText = SearchNormalizer.Normalize(text),
            DisplayOrder = request.DisplayOrder,
        };

        // Two saves in one transaction, because the record needs the new id.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.VariantAttributeValues.Add(value);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.VariantAttributeValueCreated,
                ActivityEntityTypes.VariantAttributeValue,
                value.Id,
                oldValues: null,
                newValues: VariantAttributeValueSnapshot.Of(value));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<VariantAttributeValueDetails>.Success(VariantAttributeValueDetails.Of(value));
    }

    public async Task<Result<VariantAttributeValueDetails>> UpdateValueAsync(
        int id,
        UpdateVariantAttributeValueRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var value = await _context.VariantAttributeValues
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (value is null)
        {
            return Result<VariantAttributeValueDetails>.Failure(VariantAttributeErrors.ValueNotFound);
        }

        var text = request.Value.Trim();

        if (await IsValueTakenAsync(value.AttributeId, text, id, cancellationToken))
        {
            return Result<VariantAttributeValueDetails>.Failure(VariantAttributeErrors.ValueTaken);
        }

        var before = VariantAttributeValueSnapshot.Of(value);

        value.Value = text;
        value.SearchText = SearchNormalizer.Normalize(text);
        value.DisplayOrder = request.DisplayOrder;

        // The variants that use the value are named after it.
        if (value.Value != before.Value)
        {
            var productIds = await _context.ProductVariantValues
                .Where(link => link.ValueId == id)
                .Select(link => link.Variant.ProductId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var renamed = await _namer.RefreshAsync(productIds, cancellationToken);

            if (renamed.IsFailure)
            {
                return Result<VariantAttributeValueDetails>.Failure(renamed.Error!);
            }
        }

        // The request cannot arrive without a value.
        value.IsActive = request.IsActive ?? value.IsActive;

        var after = VariantAttributeValueSnapshot.Of(value);

        if (after != before)
        {
            Record(
                ActivityActions.VariantAttributeValueUpdated,
                ActivityEntityTypes.VariantAttributeValue,
                id,
                before,
                after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<VariantAttributeValueDetails>.Success(VariantAttributeValueDetails.Of(value));
    }

    // The database ignores the letter case.
    private Task<bool> IsNameTakenAsync(
        string name,
        int? exceptId,
        CancellationToken cancellationToken) =>
        _context.VariantAttributes.AnyAsync(
            item => item.Name == name && item.Id != exceptId,
            cancellationToken);

    // A value is unique within its attribute.
    private Task<bool> IsValueTakenAsync(
        int attributeId,
        string value,
        int? exceptId,
        CancellationToken cancellationToken) =>
        _context.VariantAttributeValues.AnyAsync(
            item => item.AttributeId == attributeId && item.Value == value && item.Id != exceptId,
            cancellationToken);

    private void Record(
        string action,
        string entityType,
        int id,
        object? oldValues,
        object? newValues) =>
        _activity.Add(new ActivityEntry(action, entityType, id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
