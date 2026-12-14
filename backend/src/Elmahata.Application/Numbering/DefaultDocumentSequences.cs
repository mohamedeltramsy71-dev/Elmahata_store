using Elmahata.Domain.Numbering;

namespace Elmahata.Application.Numbering;

/// <summary>
/// The initial numbering of a branch: one sequence for every kind of document.
/// Numbers continue from year to year.
/// </summary>
public static class DefaultDocumentSequences
{
    /// <summary>The year of a sequence that never restarts.</summary>
    public const short ContinuousYear = 0;

    public static IReadOnlyDictionary<DocumentType, string?> Prefixes { get; } =
        new Dictionary<DocumentType, string?>
        {
            [DocumentType.SaleInvoice] = "S",
            [DocumentType.PurchaseInvoice] = "P",
            [DocumentType.SaleReturn] = "SR",
            [DocumentType.PurchaseReturn] = "PR",
            [DocumentType.ShippingOrder] = "SH",
            [DocumentType.WebOrder] = "W",
            [DocumentType.Exchange] = "EX",

            // No prefix: the product code service writes the code itself.
            [DocumentType.ProductCode] = null,
            [DocumentType.StockCount] = "SC",
            [DocumentType.SupplierPayment] = "SP",
            [DocumentType.CustomerPayment] = "CP",
            [DocumentType.MoneyTransaction] = "MT",
            [DocumentType.PayrollRun] = "PAY",
            [DocumentType.CarrierSettlement] = "CS",
        };

    public static IReadOnlyList<DocumentSequence> Create(int branchId) =>
        Prefixes
            .Select(item => new DocumentSequence
            {
                BranchId = branchId,
                DocType = item.Key,
                Year = ContinuousYear,
                Prefix = item.Value,
            })
            .ToList();
}
