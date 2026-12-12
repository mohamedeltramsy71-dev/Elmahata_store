using System.Globalization;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Stock;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Imports;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Imports;

/// <summary>
/// Applies a previewed file. It checks the file against the catalog again, because the catalog may
/// have changed since the preview. It leaves the transaction to the caller, as the stock services do,
/// so a refusal at any point leaves nothing behind.
/// </summary>
public sealed class ProductImportApplyService
{
    private const string InternalPrefix = "EK";
    private const int LastInternalNumber = 99_999_999;
    private const int MaxInternalAttempts = 100;
    private const int MoveChunk = 200;
    private const int UnitChunk = 500;

    private readonly IAppDbContext _context;
    private readonly IStockService _stock;
    private readonly IProductUnitService _units;
    private readonly ISerialLock _serialLock;
    private readonly IDocumentNumberService _numbers;
    private readonly IActivityLogger _activity;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly StockBranchResolver _branches;

    public ProductImportApplyService(
        IAppDbContext context,
        IStockService stock,
        IProductUnitService units,
        ISerialLock serialLock,
        IDocumentNumberService numbers,
        IActivityLogger activity,
        IClock clock,
        ICurrentUser currentUser,
        StockBranchResolver branches)
    {
        _context = context;
        _stock = stock;
        _units = units;
        _serialLock = serialLock;
        _numbers = numbers;
        _activity = activity;
        _clock = clock;
        _currentUser = currentUser;
        _branches = branches;
    }

    public async Task<Result<ImportApplyResult>> ApplyAsync(
        long id,
        bool createMissing,
        CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("An import must be applied inside a transaction.");
        }

        if (_currentUser.UserId is not { } userId)
        {
            return Fail(ImportErrors.NoUser);
        }

        var batch = await _context.ImportBatches
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        // A batch of another branch looks the same as a missing one.
        if (batch is null || (await _branches.ResolveAsync(batch.BranchId, cancellationToken)).IsFailure)
        {
            return Fail(ImportErrors.NotFound);
        }

        if (batch.Status == ImportStatus.Applied)
        {
            return Fail(ImportErrors.AlreadyApplied);
        }

        if (batch.Status != ImportStatus.Previewed)
        {
            return Fail(ImportErrors.NotPreviewed);
        }

        var document = batch.ReportJson is null ? null : JsonSerializer.Deserialize<ImportBatchDocument>(batch.ReportJson);

        if (document?.Rows is not { } rows || batch.ErrorRows > 0)
        {
            return Fail(ImportErrors.HasErrors);
        }

        var branchId = batch.BranchId;
        var appliedBefore = await _context.ImportBatches
            .IgnoreQueryFilters()
            .AnyAsync(
                item => item.BranchId == branchId && item.FileHash == batch.FileHash && item.Status == ImportStatus.Applied,
                cancellationToken);

        if (appliedBefore)
        {
            return Fail(ImportErrors.AlreadyApplied);
        }

        // The row of the batch is written first, which makes a second apply of the same batch wait
        // until this one ends. Then the status is read again, because the other one may have won.
        var now = _clock.UtcNow;
        batch.AppliedAtUtc = now;
        await _context.SaveChangesAsync(cancellationToken);

        var current = await _context.ImportBatches
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => item.Status)
            .SingleAsync(cancellationToken);

        if (current != ImportStatus.Previewed)
        {
            return Fail(ImportErrors.AlreadyApplied);
        }

        var plan = await new ProductImportPlanner(_context).BuildAsync(rows, [], cancellationToken);

        if (plan.HasErrors)
        {
            return Fail(ImportErrors.Changed($"ظهر {plan.Report.TotalErrors.ToString(CultureInfo.InvariantCulture)} خطأ."));
        }

        // Do this before catalog writes or stock movements. A sale can hold the same serials.
        await _serialLock.LockAsync(plan.Products.SelectMany(product => product.Variants)
            .SelectMany(variant => variant.Units)
            .SelectMany(unit => new[] { unit.Serial1, unit.Serial2 })
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => SerialNumber.Normalize(value!)), cancellationToken);

        var created = ImportMissing.None;

        if (plan.Report.Missing.Any)
        {
            if (!createMissing)
            {
                return Fail(ImportErrors.HasMissing);
            }

            created = plan.Report.Missing;
            await CreateMissingAsync(created, cancellationToken);
            plan = await new ProductImportPlanner(_context).BuildAsync(rows, [], cancellationToken);

            if (plan.HasErrors || plan.Report.Missing.Any)
            {
                return Fail(ImportErrors.Changed("الأسماء اللي اتضافت مش متطابقة مع الملف."));
            }
        }

        var built = await BuildCatalogAsync(plan, now, userId, cancellationToken);

        if (built.IsFailure)
        {
            return Fail(built.Error);
        }

        var stocked = await BringInStockAsync(built.Value, branchId, batch.Id, cancellationToken);

        if (stocked.IsFailure)
        {
            return Fail(stocked.Error);
        }

        batch.Status = ImportStatus.Applied;
        batch.AppliedById = userId;
        batch.ReportJson = JsonSerializer.Serialize(new ImportBatchDocument(plan.Report, null));
        _activity.Add(new ActivityEntry(
            ActivityActions.ImportApplied,
            ActivityEntityTypes.ImportBatch,
            batch.Id.ToString(CultureInfo.InvariantCulture))
        {
            NewValues = new
            {
                batch.FileName,
                batch.BranchId,
                plan.Report.Summary,
                CreatedCategories = created.Categories.Count,
                CreatedBrands = created.Brands.Count,
            },
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<ImportApplyResult>.Success(new ImportApplyResult(ImportReader.ToItem(batch), plan.Report.Summary, created));
    }

    private static Result<ImportApplyResult> Fail(Error error) => Result<ImportApplyResult>.Failure(error);

    private async Task CreateMissingAsync(ImportMissing missing, CancellationToken cancellationToken)
    {
        foreach (var name in missing.Categories)
        {
            var category = new Category { Name = name, Path = "/" };
            _context.Categories.Add(category);
            await _context.SaveChangesAsync(cancellationToken);
            category.Path = string.Create(CultureInfo.InvariantCulture, $"/{category.Id}/");
        }

        foreach (var name in missing.Brands)
        {
            _context.Brands.Add(new Brand { Name = name });
        }

        foreach (var name in missing.Attributes)
        {
            _context.VariantAttributes.Add(new VariantAttribute { Name = name });
        }

        await _context.SaveChangesAsync(cancellationToken);

        var attributes = (await _context.VariantAttributes
                .AsNoTracking()
                .Select(item => new { item.Id, item.Name })
                .ToListAsync(cancellationToken))
            .GroupBy(item => SearchNormalizer.Normalize(item.Name))
            .ToDictionary(group => group.Key, group => group.First().Id);

        foreach (var value in missing.Values)
        {
            _context.VariantAttributeValues.Add(new VariantAttributeValue
            {
                AttributeId = attributes[SearchNormalizer.Normalize(value.Attribute)],
                Value = value.Value,
                SearchText = SearchNormalizer.Normalize(value.Value),
            });
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    private async Task<Result<List<BuiltVariant>>> BuildCatalogAsync(
        ImportPlan plan,
        DateTime now,
        int userId,
        CancellationToken cancellationToken)
    {
        var valueIds = plan.Products
            .SelectMany(product => product.Variants)
            .SelectMany(variant => variant.ValueIds)
            .Where(item => item is not null)
            .Select(item => item!.Value)
            .Distinct()
            .ToList();
        var valueTexts = await _context.VariantAttributeValues
            .AsNoTracking()
            .Where(item => valueIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Value, cancellationToken);
        var productIds = plan.Products.Where(item => item.ExistingProductId is not null).Select(item => item.ExistingProductId!.Value).ToList();
        var variantIds = plan.Products.SelectMany(item => item.Variants).Where(item => item.ExistingVariantId is not null).Select(item => item.ExistingVariantId!.Value).ToList();
        var existingProducts = await _context.Products
            .Where(item => productIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var existingVariants = await _context.ProductVariants
            .Where(item => variantIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var existingCodes = (await _context.ProductCodes
                .Where(item => variantIds.Contains(item.VariantId))
                .ToListAsync(cancellationToken))
            .GroupBy(item => item.VariantId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var built = new List<BuiltVariant>();

        foreach (var planned in plan.Products)
        {
            Product product;

            if (planned.ExistingProductId is { } existingId)
            {
                product = existingProducts[existingId];
                product.CategoryId = planned.CategoryId;
                product.BrandId = planned.BrandId ?? product.BrandId;
                product.WarrantyDays = planned.WarrantyDays ?? product.WarrantyDays;
            }
            else
            {
                product = new Product
                {
                    Name = planned.Name,
                    SearchText = SearchNormalizer.Normalize(planned.Name),
                    CategoryId = planned.CategoryId,
                    BrandId = planned.BrandId,
                    IsSerialTracked = planned.IsSerialTracked,
                    WarrantyDays = planned.WarrantyDays,
                };

                for (var index = 0; index < planned.AttributeIds.Count; index++)
                {
                    product.Options.Add(new ProductOption { AttributeId = planned.AttributeIds[index]!.Value, DisplayOrder = index });
                }

                _context.Products.Add(product);
            }

            var first = planned.ExistingProductId is null;

            foreach (var variant in planned.Variants)
            {
                if (variant.ExistingVariantId is { } variantId)
                {
                    var current = existingVariants[variantId];
                    UpdateVariant(current, variant, existingCodes.GetValueOrDefault(variantId) ?? [], now, userId);
                    built.Add(new BuiltVariant(variant, current, planned.IsSerialTracked));

                    continue;
                }

                var texts = variant.ValueIds.Select(item => valueTexts[item!.Value]).ToList();
                var displayName = ProductNaming.DisplayName(product.Name, texts);

                if (displayName.Length > ProductNaming.MaxDisplayNameLength)
                {
                    return Result<List<BuiltVariant>>.Failure(ImportErrors.Changed("اسم المتغير بقى أطول من المسموح."));
                }

                var price = variant.Price!.Value;
                var entity = new ProductVariant
                {
                    AttributesKey = AttributesKey.Build(planned.AttributeIds.Select((attribute, index) => (attribute!.Value, variant.ValueIds[index]!.Value))),
                    DisplayName = displayName,
                    SearchText = ProductNaming.SearchText(displayName),
                    IsDefault = first,
                    SalePrice = price,
                    MinSalePrice = variant.MinPrice ?? price,
                    ReorderLevel = variant.ReorderLevel ?? 0,
                };

                for (var index = 0; index < planned.AttributeIds.Count; index++)
                {
                    entity.Values.Add(new ProductVariantValue { AttributeId = planned.AttributeIds[index]!.Value, ValueId = variant.ValueIds[index]!.Value });
                }

                var codes = new List<string>(variant.Codes);

                if (codes.Count == 0)
                {
                    codes.Add(await NextInternalCodeAsync(cancellationToken));
                }

                for (var index = 0; index < codes.Count; index++)
                {
                    entity.Codes.Add(NewCode(codes[index], index == 0, index == 0 ? ProductCodeType.Barcode : ProductCodeType.Other, now, userId));
                }

                product.Variants.Add(entity);
                first = false;
                built.Add(new BuiltVariant(variant, entity, planned.IsSerialTracked));
            }
        }

        // The ids of the new rows are needed for the stock.
        await _context.SaveChangesAsync(cancellationToken);

        return Result<List<BuiltVariant>>.Success(built);
    }

    private static ProductCode NewCode(string code, bool primary, ProductCodeType type, DateTime now, int userId) => new()
    {
        Code = code,
        CodeType = type,
        IsPrimary = primary,
        CreatedAtUtc = now,
        CreatedById = userId,
    };

    private static void UpdateVariant(
        ProductVariant current,
        PlannedVariant planned,
        List<ProductCode> codes,
        DateTime now,
        int userId)
    {
        if (planned.Price is { } price)
        {
            current.SalePrice = price;
        }

        if (planned.MinPrice is { } minPrice)
        {
            current.MinSalePrice = minPrice;
        }

        // The minimum never ends above the price, whichever of the two the file gave.
        if (current.MinSalePrice > current.SalePrice)
        {
            current.MinSalePrice = current.SalePrice;
        }

        current.ReorderLevel = planned.ReorderLevel ?? current.ReorderLevel;

        foreach (var code in planned.Codes.Where(code => !codes.Any(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase))))
        {
            current.Codes.Add(NewCode(code, primary: false, ProductCodeType.Other, now, userId));
        }
    }

    // One sequence serves the whole shop, because a code is unique in every branch.
    private async Task<string> NextInternalCodeAsync(CancellationToken cancellationToken)
    {
        var mainBranch = await _context.Branches
            .Where(branch => branch.IsMain)
            .Select(branch => branch.Id)
            .SingleAsync(cancellationToken);

        for (var attempt = 0; attempt < MaxInternalAttempts; attempt++)
        {
            var number = await _numbers.NextAsync(mainBranch, DocumentType.ProductCode, cancellationToken);

            if (number.Number > LastInternalNumber)
            {
                throw new InvalidOperationException("The internal product codes are used up.");
            }

            var code = InternalPrefix + number.Number.ToString("D8", CultureInfo.InvariantCulture);

            // Codes of this file that are not saved yet count too.
            var taken = await _context.ProductCodes.AnyAsync(item => item.Code == code, cancellationToken)
                || _context.ProductCodes.Local.Any(item => item.Code == code);

            if (!taken)
            {
                return code;
            }
        }

        throw new InvalidOperationException("No free internal product code was found.");
    }

    private async Task<Result> BringInStockAsync(
        List<BuiltVariant> variants,
        int branchId,
        long batchId,
        CancellationToken cancellationToken)
    {
        var lines = variants
            .Where(item => !item.IsSerial && item.Planned.ExistingVariantId is null && item.Planned.Quantity > 0)
            .Select(item => new StockLine(item.Entity.Id, item.Planned.Quantity, item.Planned.UnitCost))
            .ToList();

        foreach (var chunk in lines.Chunk(MoveChunk))
        {
            var moved = await _stock.MoveAsync(
                new StockMoveRequest(branchId, StockMovementType.OpeningBalance, StockLocation.Goods, chunk)
                {
                    ImportBatchId = batchId,
                },
                cancellationToken);

            if (moved.IsFailure)
            {
                return Result.Failure(moved.Error);
            }
        }

        var entries = variants
            .Where(item => item.IsSerial)
            .SelectMany(item => item.Planned.Units.Select(unit => new UnitEntry(
                item.Entity.Id,
                unit.Serial1,
                unit.Serial2,
                unit.Condition == SheetCondition.Used ? ProductUnitCondition.Used : ProductUnitCondition.New,
                unit.UnitCost)))
            .ToList();

        foreach (var chunk in entries.Chunk(UnitChunk))
        {
            var registered = await _units.RegisterAsync(
                new RegisterUnitsRequest(branchId, StockMovementType.OpeningBalance, StockLocation.Goods, chunk)
                {
                    ImportBatchId = batchId,
                },
                cancellationToken);

            if (registered.IsFailure)
            {
                return Result.Failure(registered.Error);
            }
        }

        return Result.Success();
    }

    private sealed record BuiltVariant(PlannedVariant Planned, ProductVariant Entity, bool IsSerial);
}
