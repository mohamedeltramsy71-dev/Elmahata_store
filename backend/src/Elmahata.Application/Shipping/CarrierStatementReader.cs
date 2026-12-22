using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class CarrierStatementReader(IAppDbContext db, StockBranchResolver branches, IBusinessCalendarProvider calendars)
{
    public Task<Result<CarrierStatement>> GetAsync(int companyId, CarrierStatementQuery query, CancellationToken token) =>
        GetCoreAsync(companyId, query, export: false, token);

    public Task<Result<CarrierStatement>> ExportAsync(int companyId, CarrierStatementQuery query, CancellationToken token) =>
        GetCoreAsync(companyId, query, export: true, token);

    private async Task<Result<CarrierStatement>> GetCoreAsync(int companyId, CarrierStatementQuery query, bool export,
        CancellationToken token)
    {
        if (OutsideCalendar(query.FromDate) || OutsideCalendar(query.ToDate) || query.FromDate > query.ToDate)
        {
            return Result<CarrierStatement>.Failure(Error.Validation("راجع بداية ونهاية فترة كشف الشركة."));
        }

        var branch = await branches.ResolveAsync(query.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<CarrierStatement>.Failure(branch.Error);
        }

        var calendar = await calendars.GetAsync(token);
        DateTime? from = query.FromDate is { } first ? calendar.GetDayRange(first).StartUtc : null;
        DateTime? until = query.ToDate is { } last ? calendar.GetDayRange(last).EndUtc : null;
        var branchId = branch.Value;
        await using var tx = await db.BeginConsistentReadAsync(token);
        var company = await db.ShippingCompanies.AsNoTracking().Where(row => row.Id == companyId)
            .Select(row => new { row.Name, row.IsActive }).SingleOrDefaultAsync(token);
        if (company is null)
        {
            return Result<CarrierStatement>.Failure(Error.NotFound("شركة الشحن غير موجودة.", "shipping_company_not_found"));
        }

        var entries = db.CarrierEntries.AsNoTracking().Where(row => row.BranchId == branchId && row.CompanyId == companyId);
        var period = entries.Where(row => (from == null || row.OccurredAtUtc >= from) &&
            (until == null || row.OccurredAtUtc < until));
        var orders = db.ShippingOrders.AsNoTracking().Where(row => row.BranchId == branchId && row.CompanyId == companyId);
        var allocations = db.CarrierAllocations.AsNoTracking()
            .Where(row => row.BranchId == branchId && row.CompanyId == companyId);

        var balances = await entries.GroupBy(_ => 1).Select(group => new
        {
            Opening = group.Sum(row => from != null && row.OccurredAtUtc < from ? row.SignedAmount : 0m),
            Closing = group.Sum(row => until == null || row.OccurredAtUtc < until ? row.SignedAmount : 0m),
            Current = group.Sum(row => row.SignedAmount),
        }).SingleOrDefaultAsync(token);
        var movements = await period.GroupBy(_ => 1).Select(group => new
        {
            Cod = group.Sum(row => row.Kind == CarrierEntryKind.CodCollected ? row.SignedAmount : 0m),
            Outbound = group.Sum(row => row.Kind == CarrierEntryKind.OutboundFee ? -row.SignedAmount : 0m),
            Return = group.Sum(row => row.Kind == CarrierEntryKind.ReturnFee ? -row.SignedAmount : 0m),
            Settlement = group.Sum(row => row.Kind == CarrierEntryKind.Settlement || row.Kind == CarrierEntryKind.SettlementReversal
                ? row.SignedAmount : 0m),
        }).SingleOrDefaultAsync(token);
        var cash = await db.CarrierSettlements.AsNoTracking().Where(row =>
                row.BranchId == branchId && row.CompanyId == companyId &&
                (from == null || row.PostedAtUtc >= from) && (until == null || row.PostedAtUtc < until))
            .GroupBy(_ => 1).Select(group => new
            {
                Received = group.Sum(row => row.NetAmount > 0m ? row.NetAmount : 0m),
                Paid = group.Sum(row => row.NetAmount < 0m ? -row.NetAmount : 0m),
                Offsets = group.Count(row => row.NetAmount == 0m),
            }).SingleOrDefaultAsync(token);

        int page = export ? 1 : query.Page;
        int pageSize = export ? ShippingReportReader.ExportLimit : query.PageSize;
        int shipmentPageNumber = export ? 1 : query.ShipmentPage;
        int shipmentPageSize = export ? ShippingReportReader.ExportLimit : query.ShipmentPageSize;

        int entryCount = await period.CountAsync(token);
        if (export && entryCount > pageSize)
        {
            return Result<CarrierStatement>.Failure(ShippingReportReader.ExportTooLarge);
        }

        var entryPage = await (
            from row in period
            join order in orders on row.ShippingOrderId equals order.Id
            join allocation in allocations on row.AllocationId equals (long?)allocation.Id into allocationMatches
            from allocation in allocationMatches.DefaultIfEmpty()
            orderby row.OccurredAtUtc, row.Id
            select new CarrierStatementEntry(row.Id, order.Id, order.Number, row.Kind, row.SignedAmount,
                row.BalanceAfter, row.OccurredAtUtc, row.ActorId, row.ShippingEventId, row.AllocationId,
                (long?)allocation.SettlementId, row.ReversalOfId, row.Reason))
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);

        var byShipment = entries.GroupBy(row => row.ShippingOrderId)
            .Select(group => new { Id = group.Key, Balance = (decimal?)group.Sum(row => row.SignedAmount) });
        var invoices = db.SaleInvoices.AsNoTracking().Where(row => row.BranchId == branchId);
        var webOrders = from fulfillment in db.WebFulfillments.AsNoTracking()
                        join order in db.WebOrders.AsNoTracking() on fulfillment.OrderId equals order.Id
                        where fulfillment.BranchId == branchId && order.BranchId == branchId
                        select new { fulfillment.ShippingOrderId, order.Number };
        var shipments =
            from order in orders
            join balance in byShipment on order.Id equals balance.Id into balanceMatches
            from balance in balanceMatches.DefaultIfEmpty()
            join invoice in invoices on order.SaleInvoiceId equals (long?)invoice.Id into invoiceMatches
            from invoice in invoiceMatches.DefaultIfEmpty()
            join web in webOrders on order.Id equals web.ShippingOrderId into webMatches
            from web in webMatches.DefaultIfEmpty()
            let openBalance = balance.Balance ?? 0m
            where !query.OnlyOutstanding || openBalance != 0m
            orderby order.Id
            select new CarrierShipmentBalance(order.Id, order.Number, order.SaleInvoiceId, invoice.Number, order.WebOrderKey,
                order.Status, order.CodExpected, order.CodCollected, openBalance, web.Number);

        int shipmentCount = await shipments.CountAsync(token);
        if (export && shipmentCount > shipmentPageSize)
        {
            return Result<CarrierStatement>.Failure(ShippingReportReader.ExportTooLarge);
        }

        var shipmentPage = await shipments.Skip((shipmentPageNumber - 1) * shipmentPageSize)
            .Take(shipmentPageSize).ToListAsync(token);
        await tx.CommitAsync(token);

        return Result<CarrierStatement>.Success(new CarrierStatement(companyId, company.Name, company.IsActive,
            branchId, query.FromDate, query.ToDate,
            new CarrierStatementTotals(balances?.Opening ?? 0m, balances?.Closing ?? 0m, balances?.Current ?? 0m,
                movements?.Cod ?? 0m, movements?.Outbound ?? 0m, movements?.Return ?? 0m, movements?.Settlement ?? 0m,
                cash?.Received ?? 0m, cash?.Paid ?? 0m, cash?.Offsets ?? 0),
            new PagedResult<CarrierStatementEntry>(entryPage, page, pageSize, entryCount),
            new PagedResult<CarrierShipmentBalance>(shipmentPage, shipmentPageNumber, shipmentPageSize, shipmentCount)));
    }

    private static bool OutsideCalendar(DateOnly? day) => day == DateOnly.MinValue || day == DateOnly.MaxValue;
}
