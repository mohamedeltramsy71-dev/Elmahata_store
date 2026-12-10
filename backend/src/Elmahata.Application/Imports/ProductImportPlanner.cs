using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Imports;

/// <summary>
/// Checks the rows of a file against the rules and against the catalog, and works out what applying them would do.
/// It writes nothing. The same plan is made again when the import is applied, because the catalog may have changed.
/// </summary>
internal sealed class ProductImportPlanner
{
    private const int MaxName = 200;
    private const int MaxCategory = 100;
    private const int MaxBrand = 100;
    private const int MaxAttribute = 50;
    private const int MaxValue = 100;
    private const int MaxCode = 100;
    private const int MaxSerial = 40;
    private const int MaxDisplayName = 300;
    private const int MaxCount = 1_000_000;
    private const int MaxWarrantyMonths = 120;
    private const int DaysInMonth = 30;
    private const int ChunkSize = 1000;
    private const decimal MaxMoney = 1_000_000_000m;

    private readonly IAppDbContext _context;

    public ProductImportPlanner(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<ImportPlan> BuildAsync(
        IReadOnlyList<SheetRow> rows,
        IReadOnlyList<SheetProblem> problems,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(problems);

        var issues = new IssueList();

        foreach (var problem in problems)
        {
            issues.Error(problem.Row, problem.Column, problem.Message);
        }

        var parsed = new List<ParsedRow>();

        foreach (var row in rows)
        {
            var item = Parse(row, issues);

            if (item is not null)
            {
                parsed.Add(item);
            }
        }

        var products = Group(parsed, issues);
        CheckRepeats(products, issues);

        var catalog = await LoadCatalogAsync(cancellationToken);
        var missing = new MissingCollector();
        var codes = await LoadCodesAsync(products, cancellationToken);
        var serials = await LoadSerialsAsync(products, cancellationToken);

        foreach (var product in products)
        {
            ResolveNames(product, catalog, missing, issues);
            ResolveValues(product, catalog, missing);
            MatchCodes(product, codes, issues);
        }

        await CheckExistingAsync(products, issues, cancellationToken);

        foreach (var product in products)
        {
            CheckVariants(product, serials, issues);
        }

        return new ImportPlan(products, BuildReport(rows.Count, products, missing, issues), issues.ErrorRows);
    }

    private static string Norm(string text) => SearchNormalizer.Normalize(text);

    private static ParsedRow? Parse(SheetRow row, IssueList issues)
    {
        var valid = true;

        void Bad(string column, string message)
        {
            issues.Error(row.RowNumber, column, message);
            valid = false;
        }

        if (row.Name is null)
        {
            Bad(ProductSheetColumns.Name, "اسم المنتج مطلوب.");
        }
        else if (row.Name.Length > MaxName)
        {
            Bad(ProductSheetColumns.Name, $"اسم المنتج أطول من {MaxName} حرف.");
        }

        if (row.Category is null)
        {
            Bad(ProductSheetColumns.Category, "الفئة مطلوبة.");
        }
        else if (row.Category.Length > MaxCategory)
        {
            Bad(ProductSheetColumns.Category, $"اسم الفئة أطول من {MaxCategory} حرف.");
        }

        if (row.Brand is { Length: > MaxBrand })
        {
            Bad(ProductSheetColumns.Brand, $"اسم الماركة أطول من {MaxBrand} حرف.");
        }

        var attributeNames = new HashSet<string>();

        foreach (var attribute in row.Attributes)
        {
            if (attribute.Name.Length > MaxAttribute || attribute.Value.Length > MaxValue)
            {
                Bad("Attributes", $"اسم الخاصية أطول من {MaxAttribute} حرف أو قيمتها أطول من {MaxValue}.");
            }
            else if (!attributeNames.Add(Norm(attribute.Name)))
            {
                Bad("Attributes", $"الخاصية {attribute.Name} مكتوبة مرتين في نفس الصف.");
            }
        }

        var codes = new List<string>();

        var allCodes = new List<string>();

        if (row.Barcode is not null)
        {
            allCodes.Add(row.Barcode);
        }

        allCodes.AddRange(row.OtherCodes);

        foreach (var code in allCodes)
        {
            if (code.Length > MaxCode)
            {
                Bad(ProductSheetColumns.Barcode, $"الكود {code} أطول من {MaxCode} حرف.");
            }
            else if (!codes.Contains(code, StringComparer.OrdinalIgnoreCase))
            {
                codes.Add(code);
            }
        }

        CheckMoney(row.Price, 2, ProductSheetColumns.Price, Bad);
        CheckMoney(row.MinPrice, 2, ProductSheetColumns.MinPrice, Bad);
        CheckMoney(row.Cost, 4, ProductSheetColumns.Cost, Bad);

        if (row.Price is { } price && row.MinPrice is { } minPrice && minPrice > price)
        {
            Bad(ProductSheetColumns.MinPrice, "الحد الأدنى للبيع أكبر من سعر البيع.");
        }

        CheckCount(row.Quantity, MaxCount, ProductSheetColumns.Quantity, Bad);
        CheckCount(row.ReorderLevel, MaxCount, ProductSheetColumns.ReorderLevel, Bad);
        CheckCount(row.WarrantyMonths, MaxWarrantyMonths, ProductSheetColumns.WarrantyMonths, Bad);

        string? serial1 = null;
        string? serial2 = null;

        if (row.Imei1 is not null)
        {
            serial1 = SerialNumber.Normalize(row.Imei1);

            if (!IsSerial(serial1))
            {
                Bad(ProductSheetColumns.Imei1, "الـ IMEI أو السيريال مش صحيح.");
            }
        }

        if (row.Imei2 is not null)
        {
            if (row.Imei1 is null)
            {
                Bad(ProductSheetColumns.Imei2, "IMEI2 لازم يتكتب مع IMEI1.");
            }
            else
            {
                serial2 = SerialNumber.Normalize(row.Imei2);

                if (!IsSerial(serial2))
                {
                    Bad(ProductSheetColumns.Imei2, "الـ IMEI أو السيريال مش صحيح.");
                }
                else if (string.Equals(serial1, serial2, StringComparison.OrdinalIgnoreCase))
                {
                    Bad(ProductSheetColumns.Imei2, "IMEI2 هو نفس IMEI1.");
                }
            }
        }

        var isSerial = serial1 is not null;

        if (isSerial && row.Cost is null)
        {
            Bad(ProductSheetColumns.Cost, "تكلفة القطعة مطلوبة لصف السيريال.");
        }

        if (!isSerial && (row.Quantity ?? 0) > 0 && row.Cost is null)
        {
            Bad(ProductSheetColumns.Cost, "التكلفة مطلوبة لما فيه كمية.");
        }

        if (isSerial && row.Quantity is not null)
        {
            issues.Warning(row.RowNumber, ProductSheetColumns.Quantity, "الكمية بتتجاهل في صفوف السيريال، كل صف قطعة واحدة.");
        }

        if (!isSerial && row.Condition is not null)
        {
            issues.Warning(row.RowNumber, ProductSheetColumns.Condition, "الحالة بتتجاهل لأن الصف من غير IMEI.");
        }

        if (!valid)
        {
            return null;
        }

        return new ParsedRow(row)
        {
            Name = row.Name!,
            Category = row.Category!,
            Codes = codes,
            Serial1 = serial1,
            Serial2 = serial2,
        };
    }

    private static void CheckMoney(decimal? value, int decimals, string column, Action<string, string> bad)
    {
        if (value is not { } amount)
        {
            return;
        }

        var scale = decimals == 2 ? 100m : 10_000m;

        if (amount < 0 || amount > MaxMoney || decimal.Truncate(amount * scale) != amount * scale)
        {
            bad(column, decimals == 2
                ? "اكتب مبلغ من صفر لحد مليار وبحد أقصى قرشين بعد العلامة."
                : "اكتب مبلغ من صفر لحد مليار وبحد أقصى أربع خانات بعد العلامة.");
        }
    }

    private static void CheckCount(int? value, int maximum, string column, Action<string, string> bad)
    {
        if (value is { } number && (number < 0 || number > maximum))
        {
            bad(column, $"القيمة لازم تكون من 0 لحد {maximum.ToString(CultureInfo.InvariantCulture)}.");
        }
    }

    private static bool IsSerial(string serial) => serial.Length <= MaxSerial && SerialNumber.IsValid(serial);

    private static string VariantKey(ParsedRow row) =>
        string.Join(
            ';',
            row.Source.Attributes
                .Select(attribute => (Name: Norm(attribute.Name), Value: Norm(attribute.Value)))
                .OrderBy(pair => pair.Name, StringComparer.Ordinal)
                .Select(pair => pair.Name + "=" + pair.Value));

    private static List<PlannedProduct> Group(List<ParsedRow> rows, IssueList issues)
    {
        var products = new List<PlannedProduct>();

        foreach (var group in rows.GroupBy(row => Norm(row.Name) + "|" + Norm(row.Category) + "|" + Norm(row.Source.Brand ?? string.Empty)))
        {
            var members = group.ToList();
            var first = members[0];
            var product = new PlannedProduct
            {
                Name = first.Name,
                Category = first.Category,
                Brand = first.Source.Brand,
                IsSerialTracked = first.IsSerial,
                FirstRow = first.Source.RowNumber,
            };

            foreach (var attribute in first.Source.Attributes)
            {
                product.AttributeNames.Add(attribute.Name);
            }

            var names = first.Source.Attributes.Select(attribute => Norm(attribute.Name)).ToHashSet();

            foreach (var row in members)
            {
                AddRow(product, row, names, issues);
            }

            products.Add(product);
        }

        return products;
    }

    private static void AddRow(PlannedProduct product, ParsedRow row, HashSet<string> names, IssueList issues)
    {
        var number = row.Source.RowNumber;

        if (row.IsSerial != product.IsSerialTracked)
        {
            issues.Error(number, ProductSheetColumns.Imei1, "صفوف المنتج الواحد لازم كلها بسيريال أو كلها من غير سيريال.");

            return;
        }

        if (!row.Source.Attributes.Select(attribute => Norm(attribute.Name)).ToHashSet().SetEquals(names))
        {
            issues.Error(number, "Attributes", "خصائص الصف لازم تكون نفس خصائص باقي صفوف المنتج.");

            return;
        }

        var displayName = string.Join(" - ", row.Source.Attributes.Select(attribute => attribute.Value).Prepend(row.Name));

        if (displayName.Length > MaxDisplayName)
        {
            issues.Error(number, ProductSheetColumns.Name, $"اسم المتغير أطول من {MaxDisplayName} حرف.");

            return;
        }

        if (row.Source.WarrantyMonths is { } months)
        {
            product.WarrantyDays ??= months * DaysInMonth;
        }

        var key = VariantKey(row);
        var variant = product.Variants.FirstOrDefault(item => item.Key == key);

        if (variant is null)
        {
            product.Variants.Add(NewVariant(product, row, key));

            return;
        }

        if (!row.IsSerial)
        {
            issues.Error(number, ProductSheetColumns.Name, $"الصف ده نفس متغير الصف {variant.RowNumber.ToString(CultureInfo.InvariantCulture)}.");

            return;
        }

        MergeInto(variant, row, issues);
    }

    private static PlannedVariant NewVariant(PlannedProduct product, ParsedRow row, string key)
    {
        var variant = new PlannedVariant(key, row.Source.RowNumber)
        {
            Price = row.Source.Price,
            MinPrice = row.Source.MinPrice,
            ReorderLevel = row.Source.ReorderLevel,
            Barcode = row.Source.Barcode,
            Quantity = row.IsSerial ? 0 : row.Source.Quantity ?? 0,
            UnitCost = row.Source.Cost,
        };

        // The values follow the attributes of the product, whatever order the row wrote them in.
        foreach (var name in product.AttributeNames)
        {
            variant.Values.Add(row.Source.Attributes.First(attribute => Norm(attribute.Name) == Norm(name)).Value);
        }

        variant.Codes.AddRange(row.Codes);

        if (row.IsSerial)
        {
            variant.Units.Add(UnitOf(row));
        }

        return variant;
    }

    private static PlannedUnit UnitOf(ParsedRow row) =>
        new(row.Source.RowNumber, row.Serial1!, row.Serial2, row.Source.Condition ?? SheetCondition.New, row.Source.Cost ?? 0m);

    // The rows of one variant that has serial numbers: each row is a piece, and the rest must agree.
    private static void MergeInto(PlannedVariant variant, ParsedRow row, IssueList issues)
    {
        var number = row.Source.RowNumber;

        if (row.Source.Price is { } price)
        {
            if (variant.Price is { } known && known != price)
            {
                issues.Error(number, ProductSheetColumns.Price, "سعر البيع مختلف عن باقي صفوف نفس المتغير.");
            }

            variant.Price ??= price;
        }

        if (row.Source.MinPrice is { } minPrice)
        {
            if (variant.MinPrice is { } known && known != minPrice)
            {
                issues.Error(number, ProductSheetColumns.MinPrice, "الحد الأدنى مختلف عن باقي صفوف نفس المتغير.");
            }

            variant.MinPrice ??= minPrice;
        }

        if (row.Source.Barcode is { } barcode)
        {
            if (variant.Barcode is { } known && !string.Equals(known, barcode, StringComparison.OrdinalIgnoreCase))
            {
                issues.Error(number, ProductSheetColumns.Barcode, "الباركود مختلف عن باقي صفوف نفس المتغير.");
            }

            variant.Barcode ??= barcode;
        }

        variant.ReorderLevel ??= row.Source.ReorderLevel;

        foreach (var code in row.Codes.Where(code => !variant.Codes.Contains(code, StringComparer.OrdinalIgnoreCase)))
        {
            variant.Codes.Add(code);
        }

        variant.Units.Add(UnitOf(row));
    }

    // A code and a serial number belong to one variant and one piece, in the whole file.
    private static void CheckRepeats(List<PlannedProduct> products, IssueList issues)
    {
        var codes = new Dictionary<string, PlannedVariant>(StringComparer.OrdinalIgnoreCase);
        var serials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var variant in products.SelectMany(product => product.Variants))
        {
            foreach (var code in variant.Codes)
            {
                if (codes.TryGetValue(code, out var owner) && owner != variant)
                {
                    issues.Error(variant.RowNumber, ProductSheetColumns.Barcode, $"الكود {code} مكتوب لمتغيرين مختلفين في الملف.");
                }
                else
                {
                    codes[code] = variant;
                }
            }

            foreach (var unit in variant.Units)
            {
                if (!serials.Add(unit.Serial1))
                {
                    issues.Error(unit.RowNumber, ProductSheetColumns.Imei1, $"السيريال {unit.Serial1} مكرر في الملف.");
                }

                if (unit.Serial2 is not null && !serials.Add(unit.Serial2))
                {
                    issues.Error(unit.RowNumber, ProductSheetColumns.Imei2, $"السيريال {unit.Serial2} مكرر في الملف.");
                }
            }
        }
    }

    private async Task<CatalogLookup> LoadCatalogAsync(CancellationToken cancellationToken)
    {
        var categories = await _context.Categories
            .AsNoTracking()
            .Select(item => new NamedRef(item.Id, item.Name, item.IsActive))
            .ToListAsync(cancellationToken);
        var brands = await _context.Brands
            .AsNoTracking()
            .Select(item => new NamedRef(item.Id, item.Name, item.IsActive))
            .ToListAsync(cancellationToken);
        var attributes = await _context.VariantAttributes
            .AsNoTracking()
            .Select(item => new NamedRef(item.Id, item.Name, item.IsActive))
            .ToListAsync(cancellationToken);
        var values = await _context.VariantAttributeValues
            .AsNoTracking()
            .Select(item => new { item.Id, item.AttributeId, item.Value, item.IsActive })
            .ToListAsync(cancellationToken);

        return new CatalogLookup(
            categories.GroupBy(item => Norm(item.Name)).ToDictionary(group => group.Key, group => group.ToList()),
            brands.GroupBy(item => Norm(item.Name)).ToDictionary(group => group.Key, group => group.ToList()),
            attributes.GroupBy(item => Norm(item.Name)).ToDictionary(group => group.Key, group => group.ToList()),
            values
                .GroupBy(item => (item.AttributeId, Norm(item.Value)))
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(item => new NamedRef(item.Id, item.Value, item.IsActive)).ToList()));
    }

    private async Task<Dictionary<string, List<CodeRef>>> LoadCodesAsync(
        List<PlannedProduct> products,
        CancellationToken cancellationToken)
    {
        var wanted = products
            .SelectMany(product => product.Variants)
            .SelectMany(variant => variant.Codes)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var found = new Dictionary<string, List<CodeRef>>(StringComparer.OrdinalIgnoreCase);

        foreach (var chunk in wanted.Chunk(ChunkSize))
        {
            var list = chunk.ToList();

            // A deactivated code still belongs to its variant, and so does a code of a deleted one.
            var rows = await _context.ProductCodes
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(code => list.Contains(code.Code))
                .Select(code => new CodeRef(code.Code, code.VariantId, code.Variant.ProductId, code.Variant.IsDeleted))
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                if (!found.TryGetValue(row.Code, out var existing))
                {
                    existing = [];
                    found[row.Code] = existing;
                }

                existing.Add(row);
            }
        }

        return found;
    }

    private async Task<HashSet<string>> LoadSerialsAsync(
        List<PlannedProduct> products,
        CancellationToken cancellationToken)
    {
        var wanted = products
            .SelectMany(product => product.Variants)
            .SelectMany(variant => variant.Units)
            .SelectMany(unit => unit.Serial2 is null ? new[] { unit.Serial1 } : new[] { unit.Serial1, unit.Serial2 })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var chunk in wanted.Chunk(ChunkSize))
        {
            var list = chunk.ToList();

            // The branch filter must not hide a piece that another branch holds.
            var units = await _context.ProductUnits
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(unit => list.Contains(unit.Serial1) || (unit.Serial2 != null && list.Contains(unit.Serial2)))
                .Select(unit => new { unit.Serial1, unit.Serial2 })
                .ToListAsync(cancellationToken);

            foreach (var unit in units)
            {
                found.Add(unit.Serial1);

                if (unit.Serial2 is not null)
                {
                    found.Add(unit.Serial2);
                }
            }
        }

        return found;
    }

    private static void ResolveNames(PlannedProduct product, CatalogLookup catalog, MissingCollector missing, IssueList issues)
    {
        product.CategoryId = Find(catalog.Categories, product.Category, ProductSheetColumns.Category, "فئة", product.FirstRow, issues, missing.Categories);

        if (product.Brand is not null)
        {
            product.BrandId = Find(catalog.Brands, product.Brand, ProductSheetColumns.Brand, "ماركة", product.FirstRow, issues, missing.Brands);
        }

        foreach (var name in product.AttributeNames)
        {
            product.AttributeIds.Add(Find(catalog.Attributes, name, "Attributes", "خاصية", product.FirstRow, issues, missing.Attributes));
        }
    }

    // Null when the name does not exist yet, which is listed as missing, or when it cannot be used.
    private static int? Find(
        Dictionary<string, List<NamedRef>> map,
        string name,
        string column,
        string label,
        int row,
        IssueList issues,
        Dictionary<string, string> missing)
    {
        var key = Norm(name);

        if (!map.TryGetValue(key, out var found))
        {
            missing.TryAdd(key, name);

            return null;
        }

        if (found.Count > 1)
        {
            issues.Error(row, column, $"في أكتر من {label} بنفس الاسم {name}.");

            return null;
        }

        if (!found[0].IsActive)
        {
            issues.Error(row, column, $"ال{label} {name} غير مفعّلة.");

            return null;
        }

        return found[0].Id;
    }

    private static void ResolveValues(PlannedProduct product, CatalogLookup catalog, MissingCollector missing)
    {
        foreach (var variant in product.Variants)
        {
            for (var index = 0; index < product.AttributeNames.Count; index++)
            {
                var attributeName = product.AttributeNames[index];
                var value = variant.Values[index];
                var attributeId = product.AttributeIds[index];

                if (attributeId is null)
                {
                    missing.AddValue(attributeName, value);
                    variant.ValueIds.Add(null);

                    continue;
                }

                if (!catalog.Values.TryGetValue((attributeId.Value, Norm(value)), out var found))
                {
                    missing.AddValue(attributeName, value);
                    variant.ValueIds.Add(null);

                    continue;
                }

                // An inactive value, or a value written twice, is reported when the variant is checked.
                variant.ValueIds.Add(found.Count == 1 && found[0].IsActive ? found[0].Id : null);
            }
        }
    }

    private static void MatchCodes(PlannedProduct product, Dictionary<string, List<CodeRef>> codes, IssueList issues)
    {
        foreach (var variant in product.Variants)
        {
            var matches = variant.Codes
                .Where(codes.ContainsKey)
                .SelectMany(code => codes[code])
                .ToList();

            if (matches.Count == 0)
            {
                continue;
            }

            if (matches.Any(match => match.VariantDeleted))
            {
                issues.Error(variant.RowNumber, ProductSheetColumns.Barcode, "الكود تابع لمتغير محذوف.");

                continue;
            }

            if (matches.Select(match => match.VariantId).Distinct().Count() > 1)
            {
                issues.Error(variant.RowNumber, ProductSheetColumns.Barcode, "أكواد الصف تابعة لأكتر من متغير موجود.");

                continue;
            }

            variant.ExistingVariantId = matches[0].VariantId;
            product.ExistingProductId ??= matches[0].ProductId;

            if (product.ExistingProductId != matches[0].ProductId)
            {
                issues.Error(variant.RowNumber, ProductSheetColumns.Barcode, "الكود تابع لمنتج غير المنتج اللي باقي صفوف المجموعة تابعة له.");
                variant.ExistingVariantId = null;
            }
        }
    }

    // The products and the variants that the file reaches, read once for all of them.
    private async Task CheckExistingAsync(
        List<PlannedProduct> products,
        IssueList issues,
        CancellationToken cancellationToken)
    {
        var ids = products
            .Where(product => product.ExistingProductId is not null)
            .Select(product => product.ExistingProductId!.Value)
            .Distinct()
            .ToList();

        if (ids.Count == 0)
        {
            return;
        }

        var existingProducts = await _context.Products
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(product => ids.Contains(product.Id))
            .Select(product => new { product.Id, product.IsSerialTracked, product.IsDeleted })
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var options = (await _context.ProductOptions
                .AsNoTracking()
                .Where(option => ids.Contains(option.ProductId))
                .Select(option => new { option.ProductId, option.AttributeId })
                .ToListAsync(cancellationToken))
            .GroupBy(option => option.ProductId)
            .ToDictionary(group => group.Key, group => group.Select(option => option.AttributeId).ToHashSet());
        var variants = await _context.ProductVariants
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(variant => ids.Contains(variant.ProductId))
            .Select(variant => new { variant.Id, variant.ProductId, variant.AttributesKey })
            .ToListAsync(cancellationToken);

        foreach (var product in products.Where(item => item.ExistingProductId is not null))
        {
            var id = product.ExistingProductId!.Value;
            var row = product.FirstRow;

            if (!existingProducts.TryGetValue(id, out var current) || current.IsDeleted)
            {
                issues.Error(row, ProductSheetColumns.Barcode, "المنتج الموجود اللي الكود تابع له محذوف.");

                continue;
            }

            if (current.IsSerialTracked != product.IsSerialTracked)
            {
                issues.Error(row, ProductSheetColumns.Imei1, "المنتج الموجود بسيريال والملف من غير (أو العكس).");

                continue;
            }

            var optionIds = options.GetValueOrDefault(id) ?? [];

            if (product.AttributeIds.Any(item => item is null) || !optionIds.SetEquals(product.AttributeIds.Select(item => item!.Value)))
            {
                issues.Error(row, "Attributes", "خصائص الصف مش نفس خصائص المنتج الموجود.");

                continue;
            }

            var keys = variants.Where(variant => variant.ProductId == id).ToList();

            foreach (var variant in product.Variants)
            {
                CheckKey(product, variant, keys.Select(item => (item.Id, item.AttributesKey)).ToList(), issues);
            }
        }
    }

    // The key is known only when every value exists. A value that is new gives a new combination.
    private static void CheckKey(
        PlannedProduct product,
        PlannedVariant variant,
        List<(int Id, string Key)> existing,
        IssueList issues)
    {
        if (variant.ValueIds.Any(item => item is null))
        {
            if (variant.ExistingVariantId is not null)
            {
                issues.Error(variant.RowNumber, "Attributes", "الكود تابع لمتغير خصائصه مختلفة عن الصف.");
            }

            return;
        }

        var key = AttributesKey.Build(product.AttributeIds.Select((attribute, index) => (attribute!.Value, variant.ValueIds[index]!.Value)));
        variant.ExistingKey = key;

        if (variant.ExistingVariantId is { } id)
        {
            var current = existing.FirstOrDefault(item => item.Id == id);

            if (current.Key != key)
            {
                issues.Error(variant.RowNumber, "Attributes", "الكود تابع لمتغير خصائصه مختلفة عن الصف.");
            }

            return;
        }

        if (existing.Any(item => item.Key == key))
        {
            issues.Error(variant.RowNumber, "Attributes", "المنتج الموجود عنده متغير بنفس الخصائص دي ومش بنفس الكود.");
        }
    }

    private static void CheckVariants(PlannedProduct product, HashSet<string> serials, IssueList issues)
    {
        foreach (var variant in product.Variants)
        {
            if (variant.ExistingVariantId is null && variant.Price is null)
            {
                issues.Error(variant.RowNumber, ProductSheetColumns.Price, "سعر البيع مطلوب للمتغير الجديد.");
            }

            if (variant.ExistingVariantId is null && variant.Barcode is null && variant.Codes.Count == 0)
            {
                issues.Warning(variant.RowNumber, ProductSheetColumns.Barcode, "من غير باركود، هياخد كود داخلي.");
            }

            if (variant.ExistingVariantId is not null && !product.IsSerialTracked && variant.Quantity > 0)
            {
                issues.Warning(variant.RowNumber, ProductSheetColumns.Quantity, "المتغير موجود، فالكمية بتتجاهل والسعر والاسم بس بيتحدّثوا.");
            }

            foreach (var unit in variant.Units)
            {
                if (serials.Contains(unit.Serial1))
                {
                    issues.Error(unit.RowNumber, ProductSheetColumns.Imei1, $"السيريال {unit.Serial1} موجود في النظام.");
                }

                if (unit.Serial2 is not null && serials.Contains(unit.Serial2))
                {
                    issues.Error(unit.RowNumber, ProductSheetColumns.Imei2, $"السيريال {unit.Serial2} موجود في النظام.");
                }
            }
        }
    }

    private static ImportReport BuildReport(
        int rows,
        List<PlannedProduct> products,
        MissingCollector missing,
        IssueList issues)
    {
        var variants = products.SelectMany(product => product.Variants).ToList();
        var openingQuantity = variants
            .Where(variant => variant.ExistingVariantId is null)
            .Sum(variant => variant.Quantity);
        var summary = new ImportSummary(
            rows,
            products.Count(product => product.ExistingProductId is null),
            products.Count(product => product.ExistingProductId is not null),
            variants.Count(variant => variant.ExistingVariantId is null),
            variants.Count(variant => variant.ExistingVariantId is not null),
            variants.Sum(variant => variant.Units.Count),
            openingQuantity);

        return new ImportReport(
            summary,
            missing.Build(),
            issues.Errors,
            issues.TotalErrors,
            issues.Warnings,
            issues.TotalWarnings);
    }

    private sealed record NamedRef(int Id, string Name, bool IsActive);

    private sealed record CodeRef(string Code, int VariantId, int ProductId, bool VariantDeleted);

    private sealed record CatalogLookup(
        Dictionary<string, List<NamedRef>> Categories,
        Dictionary<string, List<NamedRef>> Brands,
        Dictionary<string, List<NamedRef>> Attributes,
        Dictionary<(int AttributeId, string Value), List<NamedRef>> Values);

    private sealed class ParsedRow
    {
        public ParsedRow(SheetRow source)
        {
            Source = source;
        }

        public SheetRow Source { get; }

        public required string Name { get; init; }

        public required string Category { get; init; }

        public required List<string> Codes { get; init; }

        public string? Serial1 { get; init; }

        public string? Serial2 { get; init; }

        public bool IsSerial => Serial1 is not null;
    }

    private sealed class MissingCollector
    {
        private readonly Dictionary<string, string> _values = [];
        private readonly List<MissingValue> _missingValues = [];

        public Dictionary<string, string> Categories { get; } = [];

        public Dictionary<string, string> Brands { get; } = [];

        public Dictionary<string, string> Attributes { get; } = [];

        public void AddValue(string attribute, string value)
        {
            if (_values.TryAdd(Norm(attribute) + "=" + Norm(value), value))
            {
                _missingValues.Add(new MissingValue(attribute, value));
            }
        }

        public ImportMissing Build() => new(
            [.. Categories.Values.Order(StringComparer.Ordinal)],
            [.. Brands.Values.Order(StringComparer.Ordinal)],
            [.. Attributes.Values.Order(StringComparer.Ordinal)],
            _missingValues);
    }

    private sealed class IssueList
    {
        private const int Limit = 1000;

        private readonly List<ImportIssue> _errors = [];
        private readonly List<ImportIssue> _warnings = [];
        private readonly HashSet<int> _errorRows = [];

        public IReadOnlyList<ImportIssue> Errors => _errors;

        public IReadOnlyList<ImportIssue> Warnings => _warnings;

        public int TotalErrors { get; private set; }

        public int ErrorRows => _errorRows.Count;

        public int TotalWarnings { get; private set; }

        public void Error(int row, string column, string message)
        {
            TotalErrors++;
            _errorRows.Add(row);

            if (_errors.Count < Limit)
            {
                _errors.Add(new ImportIssue(row, column, message));
            }
        }

        public void Warning(int row, string column, string message)
        {
            TotalWarnings++;

            if (_warnings.Count < Limit)
            {
                _warnings.Add(new ImportIssue(row, column, message));
            }
        }
    }
}
