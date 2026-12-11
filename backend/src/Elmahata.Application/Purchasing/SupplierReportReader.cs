using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Elmahata.Domain.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>Reads supplier balances and purchasing/returns summary reports.</summary>
public sealed class SupplierReportReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly ICurrentUser _currentUser;

    public SupplierReportReader(
        IAppDbContext context,
        StockBranchResolver branches,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _currentUser = currentUser;
    }

    public async Task<Result<SupplierBalancesReport>> GetBalancesAsync(
        SupplierBalancesReportQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var (branchId, branchError) = await ResolveOptionalBranchAsync(query.BranchId, cancellationToken);
        if (branchError is not null)
        {
            return Result<SupplierBalancesReport>.Failure(branchError);
        }

        var suppliers = _context.Suppliers.AsNoTracking();

        if (query.Kind.HasValue)
        {
            suppliers = suppliers.Where(s => s.Kind == query.Kind.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            suppliers = suppliers.Where(s =>
                s.Name.Contains(search)
                || (s.Phone != null && s.Phone.Contains(search)));
        }

        var rows = await suppliers
            .Select(s => new
            {
                s.Id,
                s.Kind,
                s.Name,
                s.Phone,
                s.IsActive,
                Balance = s.BranchBalances
                    .Where(b => branchId == null || b.BranchId == branchId)
                    .Sum(b => (decimal?)b.Balance) ?? 0m,
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(r => new SupplierBalanceReportRow(
                r.Id,
                r.Kind,
                r.Name,
                r.Phone,
                r.IsActive,
                Money.Round2(r.Balance)))
            .Where(r => !query.OnlyNonZero || r.Balance != 0m)
            .OrderByDescending(r => Math.Abs(r.Balance))
            .ThenBy(r => r.SupplierName)
            .ToList();

        var totalOwed = Money.Round2(items.Where(i => i.Balance > 0m).Sum(i => i.Balance));
        var totalCredit = Money.Round2(items.Where(i => i.Balance < 0m).Sum(i => -i.Balance));
        var net = Money.Round2(totalOwed - totalCredit);

        return Result<SupplierBalancesReport>.Success(new SupplierBalancesReport(
            branchId,
            totalOwed,
            totalCredit,
            net,
            items));
    }

    public async Task<Result<PurchasesReport>> GetPurchasesAsync(
        PurchasesReportQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var (branchId, branchError) = await ResolveOptionalBranchAsync(query.BranchId, cancellationToken);
        if (branchError is not null)
        {
            return Result<PurchasesReport>.Failure(branchError);
        }

        var invoicesQuery = _context.PurchaseInvoices
            .AsNoTracking()
            .Where(i => i.Status == PurchaseInvoiceStatus.Posted);

        var returnsQuery = _context.PurchaseReturns.AsNoTracking();

        var paymentsQuery = _context.SupplierPayments
            .AsNoTracking()
            .Where(p => p.Status == SupplierPaymentStatus.Posted);

        if (branchId.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(i => i.BranchId == branchId.Value);
            returnsQuery = returnsQuery.Where(r => r.BranchId == branchId.Value);
            paymentsQuery = paymentsQuery.Where(p => p.BranchId == branchId.Value);
        }

        if (query.SupplierId.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(i => i.SupplierId == query.SupplierId.Value);
            returnsQuery = returnsQuery.Where(r => r.SupplierId == query.SupplierId.Value);
            paymentsQuery = paymentsQuery.Where(p => p.SupplierId == query.SupplierId.Value);
        }

        if (query.FromUtc.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(i => i.InvoiceDateUtc >= query.FromUtc.Value);
            returnsQuery = returnsQuery.Where(r => r.ReturnDateUtc >= query.FromUtc.Value);
            paymentsQuery = paymentsQuery.Where(p => p.PaidAtUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            invoicesQuery = invoicesQuery.Where(i => i.InvoiceDateUtc <= query.ToUtc.Value);
            returnsQuery = returnsQuery.Where(r => r.ReturnDateUtc <= query.ToUtc.Value);
            paymentsQuery = paymentsQuery.Where(p => p.PaidAtUtc <= query.ToUtc.Value);
        }

        var invoiceAgg = await invoicesQuery
            .GroupBy(i => new { i.SupplierId, SupplierName = i.Supplier.Name })
            .Select(g => new
            {
                g.Key.SupplierId,
                g.Key.SupplierName,
                Count = g.Count(),
                Total = g.Sum(x => x.Total),
                PaidAtCreation = g.Sum(x => x.PaidAtCreation),
            })
            .ToListAsync(cancellationToken);

        var returnAgg = await returnsQuery
            .GroupBy(r => new { r.SupplierId, SupplierName = r.Supplier.Name })
            .Select(g => new
            {
                g.Key.SupplierId,
                g.Key.SupplierName,
                Count = g.Count(),
                Total = g.Sum(x => x.Total),
            })
            .ToListAsync(cancellationToken);

        var paymentAgg = await paymentsQuery
            .GroupBy(p => new { p.SupplierId, SupplierName = p.Supplier.Name, p.Direction })
            .Select(g => new
            {
                g.Key.SupplierId,
                g.Key.SupplierName,
                g.Key.Direction,
                Total = g.Sum(x => x.Amount),
            })
            .ToListAsync(cancellationToken);

        var supplierNames = new Dictionary<int, string>();
        foreach (var row in invoiceAgg) supplierNames[row.SupplierId] = row.SupplierName;
        foreach (var row in returnAgg) supplierNames[row.SupplierId] = row.SupplierName;
        foreach (var row in paymentAgg) supplierNames[row.SupplierId] = row.SupplierName;

        var invBySupplier = invoiceAgg.ToDictionary(x => x.SupplierId);
        var retBySupplier = returnAgg.ToDictionary(x => x.SupplierId);

        var breakdown = supplierNames
            .Select(kvp =>
            {
                var sid = kvp.Key;
                var invCount = invBySupplier.TryGetValue(sid, out var inv) ? inv.Count : 0;
                var gross = inv is not null ? Money.Round2(inv.Total) : 0m;
                var retCount = retBySupplier.TryGetValue(sid, out var ret) ? ret.Count : 0;
                var totalRet = ret is not null ? Money.Round2(ret.Total) : 0m;
                var paid = Money.Round2(paymentAgg
                    .Where(p => p.SupplierId == sid && p.Direction == SupplierPaymentDirection.ToSupplier)
                    .Sum(p => p.Total));
                var refunded = Money.Round2(paymentAgg
                    .Where(p => p.SupplierId == sid && p.Direction == SupplierPaymentDirection.FromSupplier)
                    .Sum(p => p.Total));

                return new SupplierPurchasesBreakdown(
                    sid,
                    kvp.Value,
                    invCount,
                    gross,
                    retCount,
                    totalRet,
                    Money.Round2(gross - totalRet),
                    paid,
                    refunded);
            })
            .OrderByDescending(x => x.NetPurchases)
            .ThenBy(x => x.SupplierName)
            .ToList();

        var totalGross = Money.Round2(invoiceAgg.Sum(x => x.Total));
        var totalPaidAtCreation = Money.Round2(invoiceAgg.Sum(x => x.PaidAtCreation));
        var totalReturns = Money.Round2(returnAgg.Sum(x => x.Total));
        var totalPaid = Money.Round2(paymentAgg
            .Where(p => p.Direction == SupplierPaymentDirection.ToSupplier)
            .Sum(p => p.Total));
        var totalRefunded = Money.Round2(paymentAgg
            .Where(p => p.Direction == SupplierPaymentDirection.FromSupplier)
            .Sum(p => p.Total));

        return Result<PurchasesReport>.Success(new PurchasesReport(
            branchId,
            query.FromUtc,
            query.ToUtc,
            invoiceAgg.Sum(x => x.Count),
            totalGross,
            totalPaidAtCreation,
            returnAgg.Sum(x => x.Count),
            totalReturns,
            Money.Round2(totalGross - totalReturns),
            totalPaid,
            totalRefunded,
            breakdown));
    }

    private async Task<(int? BranchId, Error? Error)> ResolveOptionalBranchAsync(
        int? requestedBranchId,
        CancellationToken cancellationToken)
    {
        if (!requestedBranchId.HasValue && _currentUser.HasAllBranchAccess)
        {
            return (null, null);
        }

        var resolved = await _branches.ResolveAsync(requestedBranchId, cancellationToken);
        return resolved.IsSuccess
            ? (resolved.Value, null)
            : (null, resolved.Error);
    }
}