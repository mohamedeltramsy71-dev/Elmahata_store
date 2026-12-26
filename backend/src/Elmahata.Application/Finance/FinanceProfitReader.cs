using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Sales;
using Elmahata.Application.Stock;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class FinanceProfitQuery : SalePeriodQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CategoryId { get; init; }

    [EnumDataType(typeof(FinancePeriod), ErrorMessage = ValidationMessages.EnumValue)]
    public FinancePeriod? Period { get; init; }

    public DateOnly? PeriodDate { get; init; }
}

public sealed record FinanceProfitReport(int BranchId, DateTime FromUtc, DateTime ToUtcExclusive, int? CategoryId, int? CashierId,
    decimal NetGoodsSales, decimal? NetDeliveryFees, decimal KnownCostOfGoods, int CategoriesWithUnknownCost,
    decimal? GrossProfit, decimal? BranchExpenses, decimal? NetProfit, decimal? NetMarginPercent,
    IReadOnlyList<SaleMovementRow> Categories, ShippingProfitBreakdown? Shipping = null, WebTradingActivity? Web = null);

public sealed class FinanceProfitReader(IAppDbContext db, ICurrentUser actor, StockBranchResolver branches,
    IBusinessCalendarProvider calendars, PermissionService permissions, SaleMovementReader sales)
{
    public async Task<Result<FinanceProfitReport>> GetAsync(FinanceProfitQuery request, CancellationToken token)
    {
        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var branch = await branches.ResolveAsync(request.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<FinanceProfitReport>.Failure(branch.Error);
        }

        int branchId = branch.Value;
        var calendar = await calendars.GetAsync(token);
        var query = new SaleMovementQuery
        {
            BranchId = branchId, From = request.From, To = request.To, CashierId = request.CashierId, CategoryId = request.CategoryId,
        };
        var period = FinanceReportPeriods.Resolve(calendar, query.From, query.To, request.Period, request.PeriodDate);
        if (period.IsFailure)
        {
            return Result<FinanceProfitReport>.Failure(period.Error);
        }

        var range = period.Value;
        var rows = await sales.ReadInScopeAsync(query, new SaleReportScope(branchId, range), attributeCorrectionsToSeller: true, token);
        if (rows.IsFailure)
        {
            return Result<FinanceProfitReport>.Failure(rows.Error);
        }

        decimal? delivery = request.CategoryId == null ? await NetDeliveryFeesAsync(branchId, request.CashierId, range, token) : null;
        var shipping = request.CategoryId == null ? await ShippingProfit.ReadAsync(db, branchId, request.CashierId, range, token) : null;
        var web = request.CategoryId == null && request.CashierId == null
            ? await WebTradingReport.ReadAsync(db, branchId, range, token) : null;
        if (web is not null && shipping is not null)
        {
            // Shipping already includes web delivery and carrier entries.
            shipping = shipping with
            {
                RefundedDeliveryFees = shipping.RefundedDeliveryFees + web.DeliveryRefunds,
                RefusalCharges = shipping.RefusalCharges + web.RecoveredRefusalCharges,
            };
            delivery += web.DeliveryFees - web.DeliveryRefunds;
        }
        decimal? expenses = null;
        if (request.CategoryId == null && request.CashierId == null && actor.UserId is int userId
            && (await permissions.GetAccessAsync(userId, token))?.Has("Payroll.View") == true)
        {
            expenses = await db.Expenses.Where(e => e.BranchId == branchId
                    && e.RecognizedAtUtc >= range.StartUtc && e.RecognizedAtUtc < range.EndUtc)
                .SumAsync(e => e.SignedAmount, token);
        }

        await snapshot.CommitAsync(token);
        decimal goods = rows.Value.Sum(r => r.NetGoodsAmount) + (web?.NetGoodsSales ?? 0m);
        decimal knownCost = rows.Value.Sum(r => r.KnownNetCost) + (web?.KnownNetCost ?? 0m);
        int unknown = rows.Value.Count(r => r.HasUnknownCost);
        bool hasUnknown = unknown > 0 || web?.HasUnknownCost == true;
        var gross = ProfitRules.Calculate(goods, knownCost, 0m, hasUnknown).GrossProfit;
        var profit = ProfitRules.Calculate(goods + (shipping?.NetRevenue ?? 0m), knownCost,
            (expenses ?? 0m) + (shipping?.CarrierCosts ?? 0m), hasUnknown);
        return Result<FinanceProfitReport>.Success(new(branchId, range.StartUtc, range.EndUtc, query.CategoryId, query.CashierId,
            goods, delivery, knownCost, unknown, gross, expenses, expenses.HasValue ? profit.NetProfit : null,
            expenses.HasValue ? profit.MarginPercent : null, rows.Value, shipping, web));
    }

    private async Task<decimal> NetDeliveryFeesAsync(int branchId, int? cashierId, UtcRange range, CancellationToken token)
    {
        var sold = await db.SaleInvoices.Where(i => i.BranchId == branchId && i.PostedAtUtc >= range.StartUtc
                && i.PostedAtUtc < range.EndUtc && (cashierId == null || i.PostedById == cashierId))
            .SumAsync(i => i.DeliveryFee, token);
        var returned = await db.SaleReturns.Where(r => r.BranchId == branchId && r.PostedAtUtc >= range.StartUtc
                && r.PostedAtUtc < range.EndUtc && (cashierId == null || r.OriginalInvoice.PostedById == cashierId))
            .SumAsync(r => r.DeliveryFeeRefund, token);
        var cancelled = await db.SaleCancellations.Where(c => c.BranchId == branchId && c.CancelledAtUtc >= range.StartUtc
                && c.CancelledAtUtc < range.EndUtc && (cashierId == null || c.SaleInvoice.PostedById == cashierId))
            .SumAsync(c => c.SaleInvoice.DeliveryFee, token);
        return sold - returned - cancelled;
    }
}
