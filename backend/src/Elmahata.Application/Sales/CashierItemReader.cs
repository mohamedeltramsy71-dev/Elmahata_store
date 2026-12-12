using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed class CashierItemReader
{
    private static readonly Error UnknownItem = Error.NotFound("لم يتم العثور على صنف صالح للبيع بهذا الكود أو السيريال.");

    private readonly StockBranchResolver _branches;
    private readonly VariantLookupReader _catalog;
    private readonly CashierStockReader _stock;

    public CashierItemReader(StockBranchResolver branches, VariantLookupReader catalog, CashierStockReader stock)
    {
        _branches = branches;
        _catalog = catalog;
        _stock = stock;
    }

    public async Task<Result<PagedResult<CashierItem>>> SearchAsync(
        CashierItemSearchQuery request, CancellationToken cancellationToken)
    {
        var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);
        if (branch.IsFailure)
        {
            return Result<PagedResult<CashierItem>>.Failure(branch.Error);
        }

        var matches = await _catalog.SearchAsync(new VariantSearchQuery
        {
            Q = request.Q,
            Page = request.Page,
            PageSize = request.PageSize,
        }, cancellationToken);
        var available = await _stock.AvailableAsync(branch.Value,
            matches.Items.ToDictionary(item => item.VariantId, item => item.IsSerialTracked), cancellationToken);

        var items = matches.Items.Select(item => ToItem(item, available[item.VariantId])).ToList();
        return Result<PagedResult<CashierItem>>.Success(new(items, request.Page, request.PageSize, matches.TotalCount));
    }

    public async Task<Result<CashierLookupResult>> LookupAsync(
        CashierItemLookupQuery request, CancellationToken cancellationToken)
    {
        bool hasCode = !string.IsNullOrWhiteSpace(request.Code);
        bool hasSerial = !string.IsNullOrWhiteSpace(request.Serial);
        if (hasCode == hasSerial)
        {
            return Result<CashierLookupResult>.Failure(Error.Validation("أدخل كود الصنف أو السيريال في البحث."));
        }

        var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);
        if (branch.IsFailure)
        {
            return Result<CashierLookupResult>.Failure(branch.Error);
        }

        long? productUnitId = null;
        VariantSearchItem? item;
        if (hasCode)
        {
            item = await _catalog.LookupAsync(request.Code!, cancellationToken);
        }
        else
        {
            string serial = SerialNumber.Normalize(request.Serial!);
            var unit = await _stock.SellableUnits(branch.Value)
                .Where(candidate => candidate.Serial1 == serial || candidate.Serial2 == serial)
                .Select(candidate => new { candidate.Id, candidate.VariantId })
                .SingleOrDefaultAsync(cancellationToken);

            if (unit is null)
            {
                return Result<CashierLookupResult>.Failure(UnknownItem);
            }

            item = await _catalog.FindAsync(unit.VariantId, cancellationToken);
            productUnitId = unit.Id;
        }

        if (item is null)
        {
            return Result<CashierLookupResult>.Failure(UnknownItem);
        }

        var available = await _stock.AvailableAsync(branch.Value,
            new Dictionary<int, bool> { [item.VariantId] = item.IsSerialTracked }, cancellationToken);
        return Result<CashierLookupResult>.Success(new(
            branch.Value, ToItem(item, available[item.VariantId]), productUnitId));
    }

    private static CashierItem ToItem(VariantSearchItem item, int available) => new(
        item.VariantId, item.ProductId, item.ProductName, item.DisplayName, item.IsSerialTracked,
        item.SalePrice, item.MinSalePrice, item.PrimaryCode, available);
}
