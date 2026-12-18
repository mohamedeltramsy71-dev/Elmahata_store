using Elmahata.Domain.Sales;
using Elmahata.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.IntegrationTests.Support;

internal static class LegacySaleInvoices
{
    // Use only the historical columns while the database is still on an older migration.
    internal static async Task<long> SeedAsync(AppDbContext db, SaleInvoice invoice, CancellationToken token)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.SaleInvoices (Number, BranchId, PostedAtUtc, PostedById, ShiftId, CustomerId, Status,
                GrossGoods, LineDiscountTotal, InvoiceDiscountTotal, GoodsNet, DeliveryFee, Total, PaidAtPosting,
                ExchangeOffsetAtPosting, DueAtPosting, UsedAccountCreditAtPosting, IsDelivery, CreatedAtUtc)
            VALUES ({invoice.Number}, {invoice.BranchId}, {invoice.PostedAtUtc}, {invoice.PostedById}, {invoice.ShiftId},
                {invoice.CustomerId}, {(int)invoice.Status}, {invoice.GrossGoods}, {invoice.LineDiscountTotal},
                {invoice.InvoiceDiscountTotal}, {invoice.GoodsNet}, {invoice.DeliveryFee}, {invoice.Total}, {invoice.PaidAtPosting},
                {invoice.ExchangeOffsetAtPosting}, {invoice.DueAtPosting}, {invoice.UsedAccountCreditAtPosting},
                {invoice.IsDelivery}, {invoice.CreatedAtUtc});
            """, token);
        return await db.SaleInvoices.Where(row => row.BranchId == invoice.BranchId && row.Number == invoice.Number)
            .Select(row => row.Id).SingleAsync(token);
    }
}
