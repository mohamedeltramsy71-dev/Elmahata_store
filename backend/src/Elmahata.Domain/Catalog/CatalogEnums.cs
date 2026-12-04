namespace Elmahata.Domain.Catalog;

/// <summary>The first three values match the code sources of a barcode label.</summary>
public enum ProductCodeType : byte
{
    Barcode = 1,
    Code1 = 2,
    Code2 = 3,
    Other = 4,
}
