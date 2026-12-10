namespace Elmahata.Application.Imports;

/// <summary>One piece with a serial number that the file brings in.</summary>
internal sealed record PlannedUnit(int RowNumber, string Serial1, string? Serial2, SheetCondition Condition, decimal UnitCost);

/// <summary>One variant of a product in the file. It is new, or it is an existing variant that the file updates.</summary>
internal sealed class PlannedVariant
{
    public PlannedVariant(string key, int rowNumber)
    {
        Key = key;
        RowNumber = rowNumber;
    }

    /// <summary>The values in a fixed order, so that the same values give the same key.</summary>
    public string Key { get; }

    public int RowNumber { get; }

    /// <summary>The values as they are written in the file, in the order of the attributes of the product.</summary>
    public List<string> Values { get; } = [];

    /// <summary>The ids of the values, in the same order. Null for a value that does not exist yet.</summary>
    public List<int?> ValueIds { get; } = [];

    public decimal? Price { get; set; }

    public decimal? MinPrice { get; set; }

    public int? ReorderLevel { get; set; }

    public string? Barcode { get; set; }

    /// <summary>Every code of the variant in the file, the barcode first.</summary>
    public List<string> Codes { get; } = [];

    /// <summary>Only for a variant that is not followed by serial numbers.</summary>
    public int Quantity { get; set; }

    public decimal? UnitCost { get; set; }

    public List<PlannedUnit> Units { get; } = [];

    public int? ExistingVariantId { get; set; }

    public string? ExistingKey { get; set; }
}

/// <summary>The rows of the file that have the same name, category and brand.</summary>
internal sealed class PlannedProduct
{
    public required string Name { get; init; }

    public required string Category { get; init; }

    public string? Brand { get; init; }

    public bool IsSerialTracked { get; init; }

    public int? WarrantyDays { get; set; }

    public int FirstRow { get; init; }

    /// <summary>The attributes as they are written in the file, in the order the variants name their values.</summary>
    public List<string> AttributeNames { get; } = [];

    public List<int?> AttributeIds { get; } = [];

    public List<PlannedVariant> Variants { get; } = [];

    public int? CategoryId { get; set; }

    public int? BrandId { get; set; }

    public int? ExistingProductId { get; set; }
}

/// <summary>What the file is going to do, and what the preview tells about it.</summary>
internal sealed record ImportPlan(IReadOnlyList<PlannedProduct> Products, ImportReport Report, int ErrorRows)
{
    public bool HasErrors => Report.TotalErrors > 0;
}
