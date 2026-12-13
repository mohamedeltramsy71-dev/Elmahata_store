using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed class SaleMovementQuery : SalePeriodQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CategoryId { get; init; }
}

public sealed record SaleMovementRow(
    int? CategoryId, long Sold, long Returned, long Cancelled, decimal SalesAmount,
    decimal ReturnAmount, decimal CancellationAmount, decimal SalesCost, decimal ReturnCost,
    decimal CancellationCost, bool HasUnknownCost)
{
    public long NetQuantity => Sold - Returned - Cancelled;
    public decimal NetGoodsAmount => SalesAmount - ReturnAmount - CancellationAmount;
    public decimal KnownNetCost => SalesCost - ReturnCost - CancellationCost;
    public decimal? GrossProfit => HasUnknownCost ? null : NetGoodsAmount - KnownNetCost;
}

/// <summary>Reports goods movement in the period each event was posted, using recorded line costs.</summary>
public sealed class SaleMovementReader(
    IAppDbContext context, ICurrentUser user, StockBranchResolver branches, IBusinessCalendarProvider calendars)
{
    public async Task<Result<IReadOnlyList<SaleMovementRow>>> GetAsync(
        SaleMovementQuery request, CancellationToken cancellationToken)
    {
        var calendar = await calendars.GetAsync(cancellationToken);
        var scope = await SaleReportScope.ResolveAsync(request, calendar, user, branches, cancellationToken);
        if (scope.IsFailure)
        {
            return Result<IReadOnlyList<SaleMovementRow>>.Failure(scope.Error);
        }

        await using var transaction = await context.BeginConsistentReadAsync(cancellationToken);
        var result = await ReadInScopeAsync(request, scope.Value, attributeCorrectionsToSeller: false, cancellationToken);
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    internal async Task<Result<IReadOnlyList<SaleMovementRow>>> ReadInScopeAsync(SaleMovementQuery request,
        SaleReportScope scope, bool attributeCorrectionsToSeller, CancellationToken cancellationToken)
    {
        var (branchId, range) = scope;
        var lines = context.SaleInvoiceLines.AsNoTracking();
        if (request.CategoryId is int categoryId)
        {
            var categories = context.Categories.IgnoreQueryFilters().AsNoTracking();
            var path = await categories.Where(category => category.Id == categoryId)
                .Select(category => category.Path).SingleOrDefaultAsync(cancellationToken);
            if (path is null)
            {
                return Result<IReadOnlyList<SaleMovementRow>>.Failure(Error.NotFound("القسم غير موجود."));
            }

            lines = lines.Where(line => categories.Any(category =>
                category.Id == line.CategoryIdAtSale && category.Path.StartsWith(path)));
        }

        int? cashierId = request.CashierId;
        var sold = lines.Where(line =>
                line.Invoice.PostedAtUtc >= range.StartUtc && line.Invoice.PostedAtUtc < range.EndUtc
                && (branchId == null || line.Invoice.BranchId == branchId)
                && (cashierId == null || line.Invoice.PostedById == cashierId))
            .Select(line => new Movement
            {
                CategoryId = line.CategoryIdAtSale, Quantity = line.Quantity, Amount = line.NetAmount,
                Cost = line.CostAmount, Unknown = line.CostUnknown,
            });

        var returned =
            from line in lines
            join item in context.SaleReturnLines.AsNoTracking() on line.Id equals item.OriginalSaleLineId
            where item.Return.PostedAtUtc >= range.StartUtc && item.Return.PostedAtUtc < range.EndUtc
                && (branchId == null || item.Return.BranchId == branchId)
                && (cashierId == null || (attributeCorrectionsToSeller ? line.Invoice.PostedById : item.Return.PostedById) == cashierId)
            select new Movement
            {
                CategoryId = line.CategoryIdAtSale, Quantity = item.Quantity, Amount = item.NetRefund,
                Cost = item.ReversedCost, Unknown = item.CostUnknown,
            };

        var cancelled =
            from line in lines
            join item in context.SaleCancellations.AsNoTracking() on line.InvoiceId equals item.SaleInvoiceId
            where item.CancelledAtUtc >= range.StartUtc && item.CancelledAtUtc < range.EndUtc
                && (branchId == null || item.BranchId == branchId)
                && (cashierId == null || (attributeCorrectionsToSeller ? line.Invoice.PostedById : item.CancelledById) == cashierId)
            select new Movement
            {
                CategoryId = line.CategoryIdAtSale, Quantity = line.Quantity, Amount = line.NetAmount,
                Cost = line.CostAmount, Unknown = line.CostUnknown,
            };

        var sales = await AggregateAsync(sold, cancellationToken);
        var returns = await AggregateAsync(returned, cancellationToken);
        var cancellations = await AggregateAsync(cancelled, cancellationToken);

        var rows = sales.Keys.Union(returns.Keys).Union(cancellations.Keys).Order().Select(category =>
        {
            var sale = sales.GetValueOrDefault(category);
            var ret = returns.GetValueOrDefault(category);
            var cancel = cancellations.GetValueOrDefault(category);
            return new SaleMovementRow(category == 0 ? null : category, sale.Quantity, ret.Quantity, cancel.Quantity,
                sale.Amount, ret.Amount, cancel.Amount, sale.Cost, ret.Cost, cancel.Cost,
                sale.Unknown || ret.Unknown || cancel.Unknown);
        }).ToList();

        return Result<IReadOnlyList<SaleMovementRow>>.Success(rows);
    }

    private static async Task<Dictionary<int, MovementTotal>> AggregateAsync(
        IQueryable<Movement> query, CancellationToken cancellationToken)
    {
        var rows = await query.GroupBy(line => line.CategoryId ?? 0)
            .Select(group => new
            {
                CategoryId = group.Key,
                Quantity = group.Sum(line => (long)line.Quantity),
                Amount = group.Sum(line => line.Amount),
                Cost = group.Sum(line => line.Cost),
                Unknown = group.Sum(line => line.Unknown ? 1L : 0L) > 0,
            })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.CategoryId,
            row => new MovementTotal(row.Quantity, row.Amount, row.Cost, row.Unknown));
    }

    private sealed class Movement
    {
        public int? CategoryId { get; init; }
        public int Quantity { get; init; }
        public decimal Amount { get; init; }
        public decimal Cost { get; init; }
        public bool Unknown { get; init; }
    }

    private readonly record struct MovementTotal(long Quantity, decimal Amount, decimal Cost, bool Unknown);
}
