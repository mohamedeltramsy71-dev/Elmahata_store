using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Stock;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

public sealed class PromotionReportReader(IAppDbContext db, IBusinessCalendarProvider calendars,
    ICurrentUser user, StockBranchResolver branches)
{
    private const int ExportLimit = 5_000;

    public async Task<Result<PromotionReport>> ReadAsync(PromotionReportQuery query, bool export, CancellationToken token)
    {
        if ((query.Channel.HasValue && !Enum.IsDefined(query.Channel.Value)) || query.PromotionId is <= 0 ||
            query.CouponId is <= 0 || (query.PromotionId.HasValue && query.CouponId.HasValue))
            return Result<PromotionReport>.Failure(Error.Validation("راجع مرشحات تقرير العروض."));
        int? branch = null;
        if (!user.HasAllBranchAccess || query.BranchId.HasValue)
        {
            var resolved = await branches.ResolveAsync(query.BranchId, token);
            if (resolved.IsFailure) return Result<PromotionReport>.Failure(resolved.Error);
            branch = resolved.Value;
        }

        var range = FinanceReportPeriods.Resolve(await calendars.GetAsync(token), query.From, query.To, null, null);
        if (range.IsFailure) return Result<PromotionReport>.Failure(range.Error);
        var startUtc = range.Value.StartUtc;
        var to = range.Value.EndUtc;
        await using var transaction = await db.BeginConsistentReadAsync(token);

        var documents = db.PriceDocuments.AsNoTracking().Where(row =>
            (branch == null || row.BranchId == branch) && (query.Channel == null || row.Channel == query.Channel));
        var confirmed = db.WebBenefitReservations.AsNoTracking().Where(row => row.Status == WebBenefitStatus.Confirmed);
        var sales = from doc in documents
            join web in confirmed on doc.Id equals web.PriceDocumentId into matches
            from hold in matches.DefaultIfEmpty()
            where doc.Channel == PromotionChannel.Store || hold != null
            let storePosted = db.SaleInvoices.Where(row => row.Id == doc.SaleInvoiceId)
                .Select(row => (DateTime?)row.PostedAtUtc).FirstOrDefault()
            let booked = hold == null ? storePosted ?? doc.PricedAtUtc : hold.ConfirmedAtUtc ?? doc.PricedAtUtc
            where booked < to
            select new { Document = doc, Booked = booked };

        var allocations = from row in db.DiscountAllocations.AsNoTracking()
            let promotionId = db.PromotionVersions.Where(item => item.Id == row.PromotionVersionId)
                .Select(item => (long?)item.PromotionId).FirstOrDefault()
            let couponId = db.CouponVersions.Where(item => item.Id == row.CouponVersionId)
                .Select(item => (long?)item.CouponId).FirstOrDefault()
            where (query.PromotionId == null || query.PromotionId == promotionId) &&
                (query.CouponId == null || query.CouponId == couponId)
            select new { row.Id, LineId = row.PriceLineId, row.Source, row.Amount, Title = row.TitleSnapshot,
                PromotionId = promotionId, CouponId = couponId, row.PromotionVersionId, row.CouponVersionId, row.TierId, UseId = row.BenefitUseId };

        var lines = from line in db.PriceLines.AsNoTracking()
            join sale in sales on line.PriceDocumentId equals sale.Document.Id
            where sale.Booked >= startUtc ||
                db.SaleReturnLines.Any(ret => ret.OriginalSaleLineId == line.SaleInvoiceLineId &&
                    ret.Return.PostedAtUtc >= startUtc && ret.Return.PostedAtUtc < to) ||
                db.SaleCancellations.Any(cancel => cancel.SaleInvoiceId == sale.Document.SaleInvoiceId &&
                    cancel.CancelledAtUtc >= startUtc && cancel.CancelledAtUtc < to) ||
                db.WebPriceReturns.Any(ret => ret.PriceLineId == line.Id && ret.Quantity > 0 &&
                    ret.OccurredAtUtc >= startUtc && ret.OccurredAtUtc < to)
            where (query.PromotionId == null && query.CouponId == null) || allocations.Any(row => row.LineId == line.Id)
            select new { line.Id, DocumentId = line.PriceDocumentId, line.LineNo, line.VariantId, line.Quantity,
                InvoiceLineId = line.SaleInvoiceLineId, InvoiceId = sale.Document.SaleInvoiceId, sale.Document.BranchId,
                sale.Document.Channel, SaleAt = sale.Booked, Net = line.NetAmount };

        var selected = await lines.OrderByDescending(line => line.SaleAt).ThenByDescending(line => line.Id).ToListAsync(token);
        var lineIds = lines.Select(row => row.Id);
        var invoiceLineIds = lines.Where(row => row.InvoiceLineId.HasValue).Select(row => row.InvoiceLineId!.Value);
        var invoiceIds = lines.Where(row => row.InvoiceId.HasValue).Select(row => row.InvoiceId!.Value);
        var detail = (await allocations.Where(row => lineIds.Contains(row.LineId)).OrderBy(row => row.Id).ToListAsync(token)).ToLookup(row => row.LineId);
        var store = await db.SaleReturnLines.AsNoTracking()
            .Where(row => invoiceLineIds.Contains(row.OriginalSaleLineId) && row.Return.PostedAtUtc < to)
            .OrderBy(row => row.ReturnId).ThenBy(row => row.Id)
            .Select(row => new StoreReturn(row.OriginalSaleLineId, row.Return.PostedAtUtc, row.Quantity, row.NetRefund,
                row.Units.Select(unit => unit.SaleLineUnit.ProductUnitId).ToArray())).ToListAsync(token);
        var serials = (await db.SaleLineUnits.AsNoTracking().Where(row => invoiceLineIds.Contains(row.SaleLineId))
            .Select(row => new { row.SaleLineId, row.ProductUnitId }).ToListAsync(token)).ToLookup(row => row.SaleLineId, row => row.ProductUnitId);
        var cancellations = await db.SaleCancellations.AsNoTracking()
            .Where(row => invoiceIds.Contains(row.SaleInvoiceId) && row.CancelledAtUtc < to)
            .ToDictionaryAsync(row => row.SaleInvoiceId, row => row.CancelledAtUtc, token);
        var webReturns = (await db.WebPriceReturns.AsNoTracking().Where(row => lineIds.Contains(row.PriceLineId) && row.Quantity > 0 && row.OccurredAtUtc < to)
            .OrderBy(row => row.OccurredAtUtc).ThenBy(row => row.EventKey).ToListAsync(token)).ToLookup(row => row.PriceLineId);
        var returns = store.ToLookup(row => row.LineId);

        var rows = new List<PromotionReportAllocation>();
        decimal sold = 0m;
        decimal netReturned = 0m;
        foreach (var line in selected)
        {
            var events = line.InvoiceLineId is long saleLine ? returns[saleLine].ToArray() : [];
            DateTime? cancelled = line.InvoiceId is long invoice && cancellations.TryGetValue(invoice, out var at) ? at : null;
            bool issued = line.SaleAt >= startUtc;
            if (issued) sold += line.Net;
            var orderReturns = webReturns[line.Id].ToArray();
            netReturned += cancelled >= startUtc ? line.Net : events.Where(row => row.At >= startUtc).Sum(row => row.Net)
                + Share(line.Quantity, line.Net, startUtc, orderReturns.Select(row => (row.OccurredAtUtc, row.Quantity))).InPeriod;
            var units = line.InvoiceLineId is long original ? serials[original].ToArray() : [];
            foreach (var allocation in detail[line.Id])
            {
                var refund = Refund(line.Quantity, allocation.Amount, cancelled, startUtc, units, events, orderReturns);
                rows.Add(new(allocation.Id, line.DocumentId, line.Id, line.LineNo, line.VariantId, line.InvoiceId,
                    line.SaleAt, line.BranchId, line.Channel, allocation.Source, allocation.PromotionId, allocation.CouponId,
                    allocation.PromotionVersionId, allocation.CouponVersionId, allocation.TierId, allocation.UseId, allocation.Title,
                    allocation.Amount, issued ? allocation.Amount : 0m, refund.InPeriod, allocation.Amount - refund.Cumulative));
            }
        }

        var uses = await ReadUsesAsync(documents, query, startUtc, to, token);
        await transaction.CommitAsync(token);
        if (export && (rows.Count > ExportLimit || uses.Count > ExportLimit))
            return Result<PromotionReport>.Failure(Error.Validation("قلّل فترة التقرير أو أضف مرشحًا قبل التصدير."));
        var groups = rows.GroupBy(row => new { row.BranchId, row.Channel, row.Source, row.PromotionId, row.CouponId })
            .OrderBy(group => group.Key.BranchId).ThenBy(group => group.Key.Channel).ThenBy(group => group.Key.Source)
            .ThenBy(group => group.Key.PromotionId).ThenBy(group => group.Key.CouponId)
            .Select(group => new PromotionReportGroup(group.Key.BranchId, group.Key.Channel, group.Key.Source, group.Key.PromotionId,
                group.Key.CouponId, group.Sum(row => row.IssuedDiscount), group.Sum(row => row.ReturnedDiscount),
                group.Sum(row => row.RemainingDiscount))).ToArray();
        return Result<PromotionReport>.Success(new(startUtc, to, branch, groups.Sum(row => row.IssuedDiscount),
            groups.Sum(row => row.ReturnedDiscount), groups.Sum(row => row.RemainingDiscount), sold, netReturned, sold - netReturned,
            groups, uses.GroupBy(row => row.Status).OrderBy(group => group.Key).Select(group => new PromotionUseStatusTotal(group.Key, group.Count())).ToArray(),
            Page(rows, query, export), Page(uses, query, export)));
    }

    private async Task<List<PromotionReportUse>> ReadUsesAsync(IQueryable<PriceDocument> documents, PromotionReportQuery query,
        DateTime startUtc, DateTime to, CancellationToken token)
    {
        var activity = db.BenefitEvents.AsNoTracking();
        var rows = await (from use in db.BenefitUses.AsNoTracking()
            join doc in documents on use.PriceDocumentId equals doc.Id
            where (query.PromotionId == null || query.PromotionId == use.PromotionId) &&
                (query.CouponId == null || query.CouponId == use.CouponId) &&
                activity.Any(row => row.BenefitUseId == use.Id && row.OccurredAtUtc >= startUtc && row.OccurredAtUtc < to)
            from last in activity.Where(row => row.BenefitUseId == use.Id && row.OccurredAtUtc < to)
                .OrderByDescending(row => row.OccurredAtUtc).ThenByDescending(row => row.Id).Take(1)
            orderby last.OccurredAtUtc descending, use.Id descending
            select new { use.Id, use.PriceDocumentId, doc.BranchId, doc.Channel, use.PromotionId, use.CouponId,
                use.ReservedUntilUtc, last.ToStatus, last.OccurredAtUtc }).ToListAsync(token);
        return rows.Select(row => new PromotionReportUse(row.Id, row.PriceDocumentId, row.BranchId, row.Channel,
            row.PromotionId, row.CouponId, row.ToStatus, row.OccurredAtUtc, row.ReservedUntilUtc)).ToList();
    }

    private static ShareTotals Refund(int quantity, decimal amount, DateTime? cancelled, DateTime startUtc, long[] units,
        StoreReturn[] store, WebPriceReturn[] web)
    {
        if (cancelled is DateTime at) return new(at >= startUtc ? amount : 0m, amount);
        if (units.Length > 0 && store.Length > 0)
        {
            var shares = SaleReturnCalculator.AllocateSerialNet(amount, quantity, units)
                .ToDictionary(item => item.ProductUnitId, item => item.NetAmount);
            return new(store.Where(row => row.At >= startUtc).Sum(row => row.Serials.Sum(id => shares[id])),
                store.Sum(row => row.Serials.Sum(id => shares[id])));
        }
        return Share(quantity, amount, startUtc, store.Select(row => (row.At, row.Quantity))
            .Concat(web.Select(row => (row.OccurredAtUtc, row.Quantity))));
    }

    private static ShareTotals Share(int sold, decimal amount, DateTime startUtc, IEnumerable<(DateTime At, int Quantity)> events)
    {
        int prior = 0;
        decimal total = 0m;
        decimal inPeriod = 0m;
        foreach (var item in events)
        {
            decimal share = SaleReturnCalculator.CalculateQuantityReturn(sold, prior, item.Quantity, amount, 0m).NetRefund;
            total += share;
            if (item.At >= startUtc) inPeriod += share;
            prior += item.Quantity;
        }
        return new(inPeriod, total);
    }

    private static PagedResult<T> Page<T>(List<T> rows, PromotionReportQuery query, bool export) =>
        export ? new(rows, 1, Math.Max(rows.Count, 1), rows.Count)
            : new(rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray(), query.Page, query.PageSize, rows.Count);

    private sealed record StoreReturn(long LineId, DateTime At, int Quantity, decimal Net, long[] Serials);
    private sealed record ShareTotals(decimal InPeriod, decimal Cumulative);
}
