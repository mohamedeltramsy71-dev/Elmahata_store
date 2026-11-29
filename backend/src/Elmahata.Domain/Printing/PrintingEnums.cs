namespace Elmahata.Domain.Printing;

public enum PrintKind : byte
{
    BarcodeLabel = 1,
    Receipt = 2,
}

public enum BarcodeSymbology : byte
{
    Code128 = 1,
    Qr = 2,
}

public enum BarcodeCodeSource : byte
{
    Barcode = 1,
    Code1 = 2,
    Code2 = 3,
}
