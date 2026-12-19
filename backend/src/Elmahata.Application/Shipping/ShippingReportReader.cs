using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class ShippingReportReader(IAppDbContext db, StockBranchResolver branches, IBusinessCalendarProvider calendars)
{
    internal const int ExportLimit = 5_000;
    internal static readonly Error ExportTooLarge = Error.Validation(
        "نتائج التصدير كثيرة. ضيّق الفلاتر وحدد فترة أقصر.", "shipping_export_limit");

    public Task<Result<ShippingReport>> ReadAsync(ShippingReportQuery query, bool export, CancellationToken token) =>
        ReadCoreAsync(query, export, includeTotals: true, token);

    private async Task<Result<ShippingReport>> ReadCoreAsync(ShippingReportQuery query, bool export, bool includeTotals, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(query.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<ShippingReport>.Failure(branch.Error);
        }

        if (query.FromDate > query.ToDate || OutsideCalendar(query.FromDate) || OutsideCalendar(query.ToDate) ||
            query.Status == ShippingStatus.None || query.Status is { } status && !Enum.IsDefined(status) ||
            query.Settlement is { } settlement && !Enum.IsDefined(settlement))
        {
            return Result<ShippingReport>.Failure(Error.Validation("راجع الفترة وفلاتر الشحن والتسوية."));
        }

        var calendar = await calendars.GetAsync(token);
        DateTime? from = query.FromDate is { } first ? calendar.GetDayRange(first).StartUtc : null;
        DateTime? until = query.ToDate is { } last ? calendar.GetDayRange(last).EndUtc : null;
        var rows = Rows(branch.Value, query, from, until);
        await using var tx = await db.BeginConsistentReadAsync(token);
        int count = await rows.CountAsync(token);
        if (export && count > ExportLimit)
        {
            return Result<ShippingReport>.Failure(ExportTooLarge);
        }

        List<ShippingCompanyReport> companies = !includeTotals ? [] : await rows.GroupBy(row => new { row.CompanyId, row.CompanyName })
            .OrderBy(group => group.Key.CompanyName).ThenBy(group => group.Key.CompanyId)
            .Select(group => new ShippingCompanyReport(group.Key.CompanyId, group.Key.CompanyName, group.Count(),
                group.Count(row => row.Status == ShippingStatus.Dispatched),
                group.Count(row => row.Status == ShippingStatus.Delivered && row.OpenBalance != 0m),
                group.Count(row => row.Status == ShippingStatus.ReturnInTransit),
                group.Count(row => row.Status == ShippingStatus.Inspecting),
                group.Sum(row => row.PaidAtDispatch), group.Sum(row => row.CodExpected),
                group.Sum(row => row.CodCollected ?? 0m), group.Sum(row => row.CarrierFees),
                group.Sum(row => row.RefusedAtUtc != null ? row.CarrierFees : 0m),
                group.Sum(row => row.SettlementAdjustment), group.Sum(row => row.OpenBalance)))
            .ToListAsync(token);

        int page = export ? 1 : query.Page;
        int size = export ? ExportLimit : query.PageSize;
        var items = await rows.OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id)
            .Skip((page - 1) * size).Take(size).ToListAsync(token);
        await tx.CommitAsync(token);
        return Result<ShippingReport>.Success(new(branch.Value, query.FromDate, query.ToDate, query.CompanyId,
            query.GovernorateId, query.Status, query.Settlement, companies, new PagedResult<ShippingReportRow>(items, page, size, count)));
    }

    public async Task<Result<PagedResult<ShippingReportRow>>> ListAsync(ShippingReportQuery query, CancellationToken token)
    {
        var report = await ReadCoreAsync(query, export: false, includeTotals: false, token);
        return report.IsSuccess ? Result<PagedResult<ShippingReportRow>>.Success(report.Value.Shipments)
            : Result<PagedResult<ShippingReportRow>>.Failure(report.Error);
    }

    public async Task<Result<ShippingOrderDetails>> DetailAsync(long id, int? branchId, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<ShippingOrderDetails>.Failure(branch.Error);
        }

        await using var tx = await db.BeginConsistentReadAsync(token);
        var order = await db.ShippingOrders.AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == id && row.BranchId == branch.Value, token);
        if (order is null)
        {
            return Result<ShippingOrderDetails>.Failure(Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found"));
        }

        var data = await Rows(branch.Value, new ShippingReportQuery(), null, null).SingleAsync(row => row.Id == id, token);
        await tx.CommitAsync(token);
        return Result<ShippingOrderDetails>.Success(new(data, SaleShipment.FromOrder(order), order.RecipientName,
            order.RecipientPhone, order.City, order.Address, order.PostalCode, order.SaleInvoiceId, order.WebOrderKey));
    }

    private IQueryable<ShippingReportRow> Rows(int branchId, ShippingReportQuery query, DateTime? from, DateTime? until)
    {
        var orders = db.ShippingOrders.AsNoTracking().Where(row => row.BranchId == branchId &&
            (query.CompanyId == null || row.CompanyId == query.CompanyId) &&
            (query.GovernorateId == null || row.GovernorateId == query.GovernorateId) &&
            (query.Status == null || row.Status == query.Status) &&
            (from == null || row.CreatedAtUtc >= from) && (until == null || row.CreatedAtUtc < until));
        var invoices = db.SaleInvoices.AsNoTracking().Where(row => row.BranchId == branchId);
        var amounts = db.CarrierEntries.AsNoTracking().Where(row => row.BranchId == branchId)
            .GroupBy(row => row.ShippingOrderId).Select(group => new
            {
                Id = group.Key, Count = (int?)group.Count(), Balance = (decimal?)group.Sum(row => row.SignedAmount),
                Fees = (decimal?)group.Sum(row => row.Kind == CarrierEntryKind.OutboundFee || row.Kind == CarrierEntryKind.ReturnFee
                    ? -row.SignedAmount : 0m),
                Settlement = (decimal?)group.Sum(row => row.Kind == CarrierEntryKind.Settlement || row.Kind == CarrierEntryKind.SettlementReversal
                    ? row.SignedAmount : 0m),
            });

        string? search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        string? phoneSuffix = EgyptianPhone.TryNormalize(search, out var phone) ? phone[3..] : null;
        return from order in orders
               join company in db.ShippingCompanies.AsNoTracking() on order.CompanyId equals company.Id
               join invoice in invoices on order.SaleInvoiceId equals (long?)invoice.Id into invoiceMatches
               from invoice in invoiceMatches.DefaultIfEmpty()
               join amount in amounts on order.Id equals amount.Id into amountMatches
               from amount in amountMatches.DefaultIfEmpty()
               let count = amount.Count ?? 0
               let balance = amount.Balance ?? 0m
               where (search == null || order.Number.Contains(search) ||
                      (order.TrackingNo ?? "").Contains(search) ||
                      (invoice!.Number ?? "").Contains(search) ||
                      order.RecipientPhone.Contains(search) ||
                      (phoneSuffix != null && order.RecipientPhone.Replace(" ", "").Replace("-", "").Replace(".", "")
                          .Replace("(", "").Replace(")", "").EndsWith(phoneSuffix)))
                   && (query.Settlement == null ||
                       (query.Settlement == ShippingSettlementFilter.Unposted && count == 0) ||
                       (query.Settlement == ShippingSettlementFilter.Outstanding && balance != 0m) ||
                       (query.Settlement == ShippingSettlementFilter.Settled && count > 0 && balance == 0m))
               select new ShippingReportRow
               {
                   Id = order.Id, Number = order.Number, CompanyId = company.Id, CompanyName = company.Name,
                   Governorate = order.GovernorateSnapshot, InvoiceNumber = invoice!.Number, TrackingNo = order.TrackingNo,
                   Status = order.Status, CreatedAtUtc = order.CreatedAtUtc, PaidAtDispatch = order.PaidAtDispatch,
                   CodExpected = order.CodExpected, CodCollected = order.CodCollected, CarrierFees = amount.Fees ?? 0m,
                   SettlementAdjustment = amount.Settlement ?? 0m, OpenBalance = balance,
                   LedgerEntries = count, RefusedAtUtc = order.RefusedAtUtc,
               };
    }

    private static bool OutsideCalendar(DateOnly? day) => day == DateOnly.MinValue || day == DateOnly.MaxValue;
}
