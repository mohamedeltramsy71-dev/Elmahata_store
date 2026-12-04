namespace Elmahata.Domain.Inventory;

/// <summary>A piece scanned during a count.</summary>
public class StockCountUnit
{
    public long StockCountLineId { get; set; }

    public StockCountLine StockCountLine { get; set; } = null!;

    public long ProductUnitId { get; set; }

    public ProductUnit ProductUnit { get; set; } = null!;

    public DateTime ScannedAtUtc { get; set; }
}
