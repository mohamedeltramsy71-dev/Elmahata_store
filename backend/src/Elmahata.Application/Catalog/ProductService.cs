using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>
/// Adding and changing products and their variants. Nothing is deleted here, a product or a
/// variant that is no longer sold is deactivated.
/// </summary>
public sealed class ProductService
{
    private const string ChangePricePermission = "Products.ChangePrice";
    private const int MaxOptions = 6;

    private static readonly HashSet<int> NoKeep = [];

    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly CatalogAccess _access;
    private readonly VariantNamer _namer;
    private readonly ProductReader _reader;

    public ProductService(
        IAppDbContext context,
        IActivityLogger activity,
        CatalogAccess access,
        VariantNamer namer,
        ProductReader reader)
    {
        _context = context;
        _activity = activity;
        _access = access;
        _namer = namer;
        _reader = reader;
    }

    /// <summary>Adds a product together with its first variant, which is the default one.</summary>
    public async Task<Result<ProductDetails>> CreateAsync(
        CreateProductRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!await _access.HasAsync(ChangePricePermission, cancellationToken))
        {
            return Result<ProductDetails>.Failure(ProductErrors.PriceChangeForbidden);
        }

        var links = await CheckLinksAsync(request, current: null, cancellationToken);

        if (links is not null)
        {
            return Result<ProductDetails>.Failure(links);
        }

        var attributes = await LoadAttributesAsync(request.AttributeIds, keep: NoKeep, cancellationToken);

        if (attributes.IsFailure)
        {
            return Result<ProductDetails>.Failure(attributes.Error!);
        }

        var input = request.Variant;
        var priceError = CheckPrices(input.SalePrice!.Value, input.MinSalePrice!.Value);

        if (priceError is not null)
        {
            return Result<ProductDetails>.Failure(priceError);
        }

        var values = await ResolveValuesAsync(attributes.Value, input.ValueIds, keep: NoKeep, cancellationToken);

        if (values.IsFailure)
        {
            return Result<ProductDetails>.Failure(values.Error!);
        }

        var name = request.Name.Trim();
        var displayName = ProductNaming.DisplayName(name, values.Value.Select(value => value.Value));

        if (displayName.Length > ProductNaming.MaxDisplayNameLength)
        {
            return Result<ProductDetails>.Failure(ProductErrors.NameTooLong);
        }

        var product = new Product { Name = name, SearchText = SearchNormalizer.Normalize(name) };
        Apply(product, request);

        for (var index = 0; index < attributes.Value.Count; index++)
        {
            product.Options.Add(new ProductOption { AttributeId = attributes.Value[index].Id, DisplayOrder = index });
        }

        var variant = NewVariant(input, values.Value, displayName, isDefault: true);
        product.Variants.Add(variant);

        // Two saves in one transaction, because the records need the new ids.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Products.Add(product);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.ProductCreated,
                ActivityEntityTypes.Product,
                product.Id,
                oldValues: null,
                newValues: ProductSnapshot.Of(product));
            Record(
                ActivityActions.ProductVariantCreated,
                ActivityEntityTypes.ProductVariant,
                variant.Id,
                oldValues: null,
                newValues: VariantSnapshot.Of(variant));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await DetailsAsync(product.Id, cancellationToken);
    }

    public async Task<Result<ProductDetails>> UpdateAsync(
        int id,
        UpdateProductRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var product = await _context.Products
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (product is null)
        {
            return Result<ProductDetails>.Failure(ProductErrors.NotFound);
        }

        var links = await CheckLinksAsync(request, product, cancellationToken);

        if (links is not null)
        {
            return Result<ProductDetails>.Failure(links);
        }

        if (request.IsSerialTracked != product.IsSerialTracked
            && await HasStockMovementsAsync(id, cancellationToken))
        {
            return Result<ProductDetails>.Failure(ProductErrors.SerialTrackingLocked);
        }

        var before = ProductSnapshot.Of(product);
        var name = request.Name.Trim();

        Apply(product, request);

        if (name != product.Name)
        {
            product.Name = name;
            product.SearchText = SearchNormalizer.Normalize(name);

            var renamed = await _namer.RefreshAsync([id], cancellationToken);

            if (renamed.IsFailure)
            {
                return Result<ProductDetails>.Failure(renamed.Error!);
            }
        }

        // The request cannot arrive without a value.
        product.IsActive = request.IsActive ?? product.IsActive;

        var after = ProductSnapshot.Of(product);

        if (after != before)
        {
            Record(ActivityActions.ProductUpdated, ActivityEntityTypes.Product, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return await DetailsAsync(id, cancellationToken);
    }

    /// <summary>
    /// Changes the attributes of a product that has one variant, and gives that variant its values.
    /// Once a product has several variants its attributes stay as they are.
    /// </summary>
    public async Task<Result<ProductDetails>> UpdateOptionsAsync(
        int id,
        UpdateProductOptionsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var product = await _context.Products
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (product is null)
        {
            return Result<ProductDetails>.Failure(ProductErrors.NotFound);
        }

        var variants = await _context.ProductVariants
            .Where(item => item.ProductId == id)
            .ToListAsync(cancellationToken);

        if (variants.Count != 1)
        {
            return Result<ProductDetails>.Failure(ProductErrors.HasManyVariants);
        }

        var variant = variants[0];
        var oldOptions = await _context.ProductOptions
            .Where(option => option.ProductId == id)
            .ToListAsync(cancellationToken);
        var oldLinks = await _context.ProductVariantValues
            .Where(link => link.VariantId == variant.Id)
            .ToListAsync(cancellationToken);

        var attributes = await LoadAttributesAsync(
            request.AttributeIds,
            oldOptions.Select(option => option.AttributeId).ToHashSet(),
            cancellationToken);

        if (attributes.IsFailure)
        {
            return Result<ProductDetails>.Failure(attributes.Error!);
        }

        var values = await ResolveValuesAsync(
            attributes.Value,
            request.ValueIds,
            oldLinks.Select(link => link.ValueId).ToHashSet(),
            cancellationToken);

        if (values.IsFailure)
        {
            return Result<ProductDetails>.Failure(values.Error!);
        }

        var displayName = ProductNaming.DisplayName(product.Name, values.Value.Select(value => value.Value));

        if (displayName.Length > ProductNaming.MaxDisplayNameLength)
        {
            return Result<ProductDetails>.Failure(ProductErrors.NameTooLong);
        }

        var before = new ProductOptionsSnapshot(
            string.Join(',', oldOptions.OrderBy(option => option.DisplayOrder).Select(option => option.AttributeId)),
            variant.AttributesKey);

        // The rows are compared and not replaced, because a removed key cannot be added again in one save.
        var newIds = attributes.Value.Select(attribute => attribute.Id).ToHashSet();

        _context.ProductOptions.RemoveRange(oldOptions.Where(option => !newIds.Contains(option.AttributeId)));

        for (var index = 0; index < attributes.Value.Count; index++)
        {
            var attributeId = attributes.Value[index].Id;
            var option = oldOptions.FirstOrDefault(item => item.AttributeId == attributeId);

            if (option is null)
            {
                _context.ProductOptions.Add(
                    new ProductOption { ProductId = id, AttributeId = attributeId, DisplayOrder = index });
            }
            else
            {
                option.DisplayOrder = index;
            }
        }

        SetValues(variant, oldLinks, values.Value);
        variant.AttributesKey = KeyOf(values.Value);
        variant.DisplayName = displayName;
        variant.SearchText = ProductNaming.SearchText(displayName);

        Record(
            ActivityActions.ProductOptionsChanged,
            ActivityEntityTypes.Product,
            id,
            before,
            new ProductOptionsSnapshot(
                string.Join(',', attributes.Value.Select(attribute => attribute.Id)),
                variant.AttributesKey));
        await _context.SaveChangesAsync(cancellationToken);

        return await DetailsAsync(id, cancellationToken);
    }

    public async Task<Result<VariantDetails>> CreateVariantAsync(
        int productId,
        CreateVariantRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!await _access.HasAsync(ChangePricePermission, cancellationToken))
        {
            return Result<VariantDetails>.Failure(ProductErrors.PriceChangeForbidden);
        }

        var product = await _context.Products
            .SingleOrDefaultAsync(item => item.Id == productId, cancellationToken);

        if (product is null)
        {
            return Result<VariantDetails>.Failure(ProductErrors.NotFound);
        }

        var attributes = await OptionAttributesAsync(productId, cancellationToken);

        if (attributes.Count == 0)
        {
            return Result<VariantDetails>.Failure(ProductErrors.HasNoOptions);
        }

        var priceError = CheckPrices(request.SalePrice!.Value, request.MinSalePrice!.Value);

        if (priceError is not null)
        {
            return Result<VariantDetails>.Failure(priceError);
        }

        var values = await ResolveValuesAsync(attributes, request.ValueIds, keep: NoKeep, cancellationToken);

        if (values.IsFailure)
        {
            return Result<VariantDetails>.Failure(values.Error!);
        }

        var key = KeyOf(values.Value);

        if (await IsKeyTakenAsync(productId, key, exceptId: null, cancellationToken))
        {
            return Result<VariantDetails>.Failure(ProductErrors.DuplicateVariant);
        }

        var displayName = ProductNaming.DisplayName(product.Name, values.Value.Select(value => value.Value));

        if (displayName.Length > ProductNaming.MaxDisplayNameLength)
        {
            return Result<VariantDetails>.Failure(ProductErrors.NameTooLong);
        }

        var variant = NewVariant(request, values.Value, displayName, isDefault: false);
        variant.ProductId = productId;

        // Two saves in one transaction, because the record needs the new id.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.ProductVariants.Add(variant);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.ProductVariantCreated,
                ActivityEntityTypes.ProductVariant,
                variant.Id,
                oldValues: null,
                newValues: VariantSnapshot.Of(variant));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await VariantDetailsAsync(variant.Id, cancellationToken);
    }

    public async Task<Result<VariantDetails>> UpdateVariantAsync(
        int id,
        UpdateVariantRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var variant = await _context.ProductVariants
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        var product = variant is null
            ? null
            : await _context.Products.SingleOrDefaultAsync(item => item.Id == variant.ProductId, cancellationToken);

        if (variant is null || product is null)
        {
            return Result<VariantDetails>.Failure(ProductErrors.VariantNotFound);
        }

        var salePrice = request.SalePrice!.Value;
        var minSalePrice = request.MinSalePrice!.Value;

        // Keeping the prices as they are needs no permission, so a user without it can still edit the rest.
        if ((salePrice != variant.SalePrice || minSalePrice != variant.MinSalePrice)
            && !await _access.HasAsync(ChangePricePermission, cancellationToken))
        {
            return Result<VariantDetails>.Failure(ProductErrors.PriceChangeForbidden);
        }

        var priceError = CheckPrices(salePrice, minSalePrice);

        if (priceError is not null)
        {
            return Result<VariantDetails>.Failure(priceError);
        }

        var attributes = await OptionAttributesAsync(product.Id, cancellationToken);
        var oldLinks = await _context.ProductVariantValues
            .Where(link => link.VariantId == id)
            .ToListAsync(cancellationToken);
        var values = await ResolveValuesAsync(
            attributes,
            request.ValueIds,
            oldLinks.Select(link => link.ValueId).ToHashSet(),
            cancellationToken);

        if (values.IsFailure)
        {
            return Result<VariantDetails>.Failure(values.Error!);
        }

        var key = KeyOf(values.Value);

        if (await IsKeyTakenAsync(product.Id, key, id, cancellationToken))
        {
            return Result<VariantDetails>.Failure(ProductErrors.DuplicateVariant);
        }

        var displayName = ProductNaming.DisplayName(product.Name, values.Value.Select(value => value.Value));

        if (displayName.Length > ProductNaming.MaxDisplayNameLength)
        {
            return Result<VariantDetails>.Failure(ProductErrors.NameTooLong);
        }

        var before = VariantSnapshot.Of(variant);

        SetValues(variant, oldLinks, values.Value);
        variant.AttributesKey = key;
        variant.DisplayName = displayName;
        variant.SearchText = ProductNaming.SearchText(displayName);
        variant.SalePrice = salePrice;
        variant.MinSalePrice = minSalePrice;
        variant.WebPrice = request.WebPrice;
        variant.ReorderLevel = request.ReorderLevel;

        // The request cannot arrive without a value.
        variant.IsActive = request.IsActive ?? variant.IsActive;

        var after = VariantSnapshot.Of(variant);

        if (after != before)
        {
            Record(
                ActivityActions.ProductVariantUpdated,
                ActivityEntityTypes.ProductVariant,
                id,
                before,
                after);
        }

        // The values may have been the only change, and they are saved with the variant.
        await _context.SaveChangesAsync(cancellationToken);

        return await VariantDetailsAsync(id, cancellationToken);
    }

    private static void Apply(Product product, ProductDetailsRequest request)
    {
        product.CategoryId = request.CategoryId;
        product.BrandId = request.BrandId;
        product.Description = Blank(request.Description);
        product.IsSerialTracked = request.IsSerialTracked ?? product.IsSerialTracked;
        product.ReturnAllowed = request.ReturnAllowed ?? product.ReturnAllowed;
        product.ReturnDays = request.ReturnDays;
        product.ExchangeDays = request.ExchangeDays;
        product.WarrantyDays = request.WarrantyDays;
        product.PolicyNotes = Blank(request.PolicyNotes);
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Error? CheckPrices(decimal salePrice, decimal minSalePrice) =>
        minSalePrice > salePrice ? ProductErrors.MinPriceAboveSalePrice : null;

    private static string KeyOf(IReadOnlyList<VariantAttributeValue> values) =>
        AttributesKey.Build(values.Select(value => (value.AttributeId, value.Id)));

    private static ProductVariant NewVariant(
        VariantDetailsRequest request,
        IReadOnlyList<VariantAttributeValue> values,
        string displayName,
        bool isDefault)
    {
        var variant = new ProductVariant
        {
            AttributesKey = KeyOf(values),
            DisplayName = displayName,
            SearchText = ProductNaming.SearchText(displayName),
            IsDefault = isDefault,
            SalePrice = request.SalePrice!.Value,
            MinSalePrice = request.MinSalePrice!.Value,
            WebPrice = request.WebPrice,
            ReorderLevel = request.ReorderLevel,
        };

        foreach (var value in values)
        {
            variant.Values.Add(new ProductVariantValue { AttributeId = value.AttributeId, ValueId = value.Id });
        }

        return variant;
    }

    // The rows are compared and not replaced, because a removed key cannot be added again in one save.
    private void SetValues(
        ProductVariant variant,
        List<ProductVariantValue> oldLinks,
        IReadOnlyList<VariantAttributeValue> values)
    {
        var attributeIds = values.Select(value => value.AttributeId).ToHashSet();

        _context.ProductVariantValues.RemoveRange(oldLinks.Where(link => !attributeIds.Contains(link.AttributeId)));

        foreach (var value in values)
        {
            var link = oldLinks.FirstOrDefault(item => item.AttributeId == value.AttributeId);

            if (link is null)
            {
                _context.ProductVariantValues.Add(
                    new ProductVariantValue { VariantId = variant.Id, AttributeId = value.AttributeId, ValueId = value.Id });
            }
            else
            {
                link.ValueId = value.Id;
            }
        }
    }

    /// <summary>The category and the brand must exist and be active, unless the product already has them.</summary>
    private async Task<Error?> CheckLinksAsync(
        ProductDetailsRequest request,
        Product? current,
        CancellationToken cancellationToken)
    {
        if (request.CategoryId is { } categoryId
            && categoryId != current?.CategoryId
            && !await _context.Categories.AnyAsync(
                category => category.Id == categoryId && category.IsActive,
                cancellationToken))
        {
            return ProductErrors.CategoryUnavailable;
        }

        if (request.BrandId is { } brandId
            && brandId != current?.BrandId
            && !await _context.Brands.AnyAsync(
                brand => brand.Id == brandId && brand.IsActive,
                cancellationToken))
        {
            return ProductErrors.BrandUnavailable;
        }

        return null;
    }

    /// <summary>The attributes in the order given. One that is already in use may have been deactivated since.</summary>
    private async Task<Result<IReadOnlyList<VariantAttribute>>> LoadAttributesAsync(
        IReadOnlyList<int> attributeIds,
        IReadOnlySet<int> keep,
        CancellationToken cancellationToken)
    {
        if (attributeIds.Count > MaxOptions)
        {
            return Result<IReadOnlyList<VariantAttribute>>.Failure(ProductErrors.TooManyAttributes);
        }

        if (attributeIds.Distinct().Count() != attributeIds.Count)
        {
            return Result<IReadOnlyList<VariantAttribute>>.Failure(ProductErrors.DuplicateAttributes);
        }

        var ids = attributeIds.ToList();
        var found = await _context.VariantAttributes
            .Where(attribute => ids.Contains(attribute.Id))
            .ToListAsync(cancellationToken);

        if (found.Count != ids.Count || found.Any(attribute => !attribute.IsActive && !keep.Contains(attribute.Id)))
        {
            return Result<IReadOnlyList<VariantAttribute>>.Failure(ProductErrors.AttributeUnavailable);
        }

        IReadOnlyList<VariantAttribute> ordered = ids
            .Select(id => found.Single(attribute => attribute.Id == id))
            .ToList();

        return Result<IReadOnlyList<VariantAttribute>>.Success(ordered);
    }

    /// <summary>One value for each attribute, in the order of the attributes.</summary>
    private async Task<Result<IReadOnlyList<VariantAttributeValue>>> ResolveValuesAsync(
        IReadOnlyList<VariantAttribute> attributes,
        IReadOnlyList<int> valueIds,
        IReadOnlySet<int> keep,
        CancellationToken cancellationToken)
    {
        var ids = valueIds.Distinct().ToList();

        if (ids.Count != valueIds.Count || ids.Count != attributes.Count)
        {
            return Result<IReadOnlyList<VariantAttributeValue>>.Failure(ProductErrors.ValuesMismatch);
        }

        var found = await _context.VariantAttributeValues
            .Where(value => ids.Contains(value.Id))
            .ToListAsync(cancellationToken);

        if (found.Count != ids.Count)
        {
            return Result<IReadOnlyList<VariantAttributeValue>>.Failure(ProductErrors.ValueUnavailable);
        }

        var ordered = new List<VariantAttributeValue>(attributes.Count);

        foreach (var attribute in attributes)
        {
            var value = found.SingleOrDefault(item => item.AttributeId == attribute.Id);

            if (value is null)
            {
                return Result<IReadOnlyList<VariantAttributeValue>>.Failure(ProductErrors.ValuesMismatch);
            }

            // Only a new use needs an active attribute and value.
            if (!keep.Contains(value.Id) && !(value.IsActive && attribute.IsActive))
            {
                return Result<IReadOnlyList<VariantAttributeValue>>.Failure(ProductErrors.ValueUnavailable);
            }

            ordered.Add(value);
        }

        return Result<IReadOnlyList<VariantAttributeValue>>.Success(ordered);
    }

    private async Task<IReadOnlyList<VariantAttribute>> OptionAttributesAsync(
        int productId,
        CancellationToken cancellationToken)
    {
        var options = await _context.ProductOptions
            .Where(option => option.ProductId == productId)
            .OrderBy(option => option.DisplayOrder)
            .Select(option => option.AttributeId)
            .ToListAsync(cancellationToken);
        var attributes = await _context.VariantAttributes
            .Where(attribute => options.Contains(attribute.Id))
            .ToListAsync(cancellationToken);

        return options.Select(id => attributes.Single(attribute => attribute.Id == id)).ToList();
    }

    private Task<bool> IsKeyTakenAsync(
        int productId,
        string key,
        int? exceptId,
        CancellationToken cancellationToken) =>
        _context.ProductVariants.AnyAsync(
            variant => variant.ProductId == productId && variant.AttributesKey == key && variant.Id != exceptId,
            cancellationToken);

    // Movements are limited to the branch of the user, and what counts here is every branch.
    private async Task<bool> HasStockMovementsAsync(int productId, CancellationToken cancellationToken)
    {
        var variantIds = await _context.ProductVariants
            .IgnoreQueryFilters()
            .Where(variant => variant.ProductId == productId)
            .Select(variant => variant.Id)
            .ToListAsync(cancellationToken);

        return await _context.StockMovements
            .IgnoreQueryFilters()
            .AnyAsync(movement => variantIds.Contains(movement.VariantId), cancellationToken);
    }

    private async Task<Result<ProductDetails>> DetailsAsync(int id, CancellationToken cancellationToken)
    {
        var details = await _reader.GetAsync(id, cancellationToken);

        return details is null
            ? Result<ProductDetails>.Failure(ProductErrors.NotFound)
            : Result<ProductDetails>.Success(details);
    }

    private async Task<Result<VariantDetails>> VariantDetailsAsync(int id, CancellationToken cancellationToken)
    {
        var details = await _reader.GetVariantAsync(id, cancellationToken);

        return details is null
            ? Result<VariantDetails>.Failure(ProductErrors.VariantNotFound)
            : Result<VariantDetails>.Success(details);
    }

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
