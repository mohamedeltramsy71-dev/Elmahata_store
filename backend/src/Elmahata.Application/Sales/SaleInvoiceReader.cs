using System.Linq.Expressions;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed class SaleInvoiceReader(
    IAppDbContext context, ICurrentUser user, StockBranchResolver branches, IBusinessCalendarProvider calendars)
{
    private const int ExportLimit = 10_000;

    private static readonly Expression<Func<SaleInvoice, SaleInvoiceRow>> Row = invoice => new(
        invoice.Id, invoice.Number, invoice.BranchId, invoice.Branch.Name, invoice.PostedById, invoice.PostedBy.FullName,
        invoice.CustomerNameSnapshot, invoice.CustomerPhoneSnapshot, invoice.PostedAtUtc, invoice.Status,
        invoice.Total, invoice.PaidAtPosting, invoice.DueAtPosting,
        invoice.UsedAccountCreditAtPosting, invoice.ExchangeOffsetAtPosting);

    internal static IQueryable<CustomerPayment> OriginalReceipts(IAppDbContext database) =>
        database.CustomerPayments.AsNoTracking().Where(payment =>
            payment.Direction == CustomerPaymentDirection.Receipt
            && (payment.Purpose == CustomerPaymentPurpose.InvoiceReceipt
                || payment.Purpose == CustomerPaymentPurpose.ExchangeDifference));

    public async Task<Result<SaleInvoiceList>> ListAsync(SaleInvoiceListQuery filter, CancellationToken cancellationToken)
    {
        var filtered = await FilterAsync(filter, cancellationToken);
        if (filtered.IsFailure)
        {
            return Result<SaleInvoiceList>.Failure(filtered.Error);
        }

        await using var transaction = await context.BeginConsistentReadAsync(cancellationToken);
        var invoices = filtered.Value;
        int count = await invoices.CountAsync(cancellationToken);
        long offset = ((long)filter.Page - 1) * filter.PageSize;
        var rows = offset >= count
            ? []
            : await Order(invoices).Skip((int)offset).Take(filter.PageSize).Select(Row).ToListAsync(cancellationToken);

        var cashiers = await invoices
            .GroupBy(invoice => new { invoice.PostedById, invoice.PostedBy.FullName })
            .Select(group => new CashierInvoiceTotal(group.Key.PostedById, group.Key.FullName,
                group.Count(), group.Sum(invoice => invoice.Total), group.Sum(invoice => invoice.PaidAtPosting)))
            .ToListAsync(cancellationToken);

        var payments = await (
                from invoice in invoices
                join payment in OriginalReceipts(context) on invoice.Id equals payment.InvoiceId
                where filter.PaymentKind == null || payment.PaymentMethodKindSnapshot == filter.PaymentKind
                group payment by new
                {
                    invoice.PostedById, payment.PaymentMethodId, payment.PaymentMethodNameSnapshot,
                    payment.PaymentMethodKindSnapshot,
                }
                into receipts
                select new InvoicePaymentTotal(receipts.Key.PostedById, receipts.Key.PaymentMethodId,
                    receipts.Key.PaymentMethodNameSnapshot, receipts.Key.PaymentMethodKindSnapshot,
                    receipts.Sum(payment => payment.Amount)))
            .ToListAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return Result<SaleInvoiceList>.Success(new(
            new PagedResult<SaleInvoiceRow>(rows, filter.Page, filter.PageSize, count), cashiers.OrderBy(total => total.CashierId).ToList(),
            payments.OrderBy(payment => payment.CashierId).ThenBy(payment => payment.PaymentMethodId)
                .ThenBy(payment => payment.PaymentMethodName, StringComparer.Ordinal).ToList()));
    }

    public async Task<Result<IReadOnlyList<SaleInvoiceRow>>> ExportAsync(
        SaleInvoiceFilter filter, CancellationToken cancellationToken)
    {
        var filtered = await FilterAsync(filter, cancellationToken);
        if (filtered.IsFailure)
        {
            return Result<IReadOnlyList<SaleInvoiceRow>>.Failure(filtered.Error);
        }

        var rows = await Order(filtered.Value).Take(ExportLimit + 1).Select(Row).ToListAsync(cancellationToken);
        return rows.Count > ExportLimit
            ? Result<IReadOnlyList<SaleInvoiceRow>>.Failure(Error.Validation(
                "التصدير يدعم حتى ١٠٬٠٠٠ فاتورة. قلّل نطاق البحث.", "sale_invoice_export_limit"))
            : Result<IReadOnlyList<SaleInvoiceRow>>.Success(rows);
    }

    private async Task<Result<IQueryable<SaleInvoice>>> FilterAsync(
        SaleInvoiceFilter filter, CancellationToken cancellationToken)
    {
        var calendar = await calendars.GetAsync(cancellationToken);
        var scope = await SaleReportScope.ResolveAsync(filter, calendar, user, branches, cancellationToken);
        if (scope.IsFailure)
        {
            return Result<IQueryable<SaleInvoice>>.Failure(scope.Error);
        }

        var (branchId, range) = scope.Value;
        var visible = context.SaleInvoices.AsNoTracking();
        var invoices = visible.Where(invoice => invoice.PostedAtUtc >= range.StartUtc
            && invoice.PostedAtUtc < range.EndUtc
            && (branchId == null || invoice.BranchId == branchId));

        if (filter.CashierId is int cashierId)
        {
            invoices = invoices.Where(invoice => invoice.PostedById == cashierId);
        }

        if (filter.Status is { } status)
        {
            invoices = invoices.Where(invoice => invoice.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(filter.Number))
        {
            string number = filter.Number.Trim();
            invoices = invoices.Where(invoice => invoice.Number.Contains(number));
        }

        if (!string.IsNullOrWhiteSpace(filter.Phone))
        {
            if (!EgyptianPhone.TryNormalize(filter.Phone, out var phone))
            {
                return Result<IQueryable<SaleInvoice>>.Failure(Error.Validation("رقم الهاتف غير صحيح."));
            }

            string enteredPhone = filter.Phone.Trim();
            string localPhone = "0" + phone[3..];
            invoices = invoices.Where(invoice => invoice.CustomerPhoneSnapshot == phone
                || invoice.CustomerPhoneSnapshot == localPhone || invoice.CustomerPhoneSnapshot == enteredPhone
                || (invoice.CustomerId != null && (invoice.Customer!.NormalizedPhone == phone
                    || visible.Any(history => history.CustomerId == invoice.CustomerId
                        && (history.CustomerPhoneSnapshot == phone || history.CustomerPhoneSnapshot == localPhone
                            || history.CustomerPhoneSnapshot == enteredPhone)))));
        }

        if (!string.IsNullOrWhiteSpace(filter.Barcode))
        {
            string barcode = filter.Barcode.Trim();
            invoices = invoices.Where(invoice => invoice.Lines.Any(line => line.CodeSnapshot == barcode
                || context.ProductCodes.Any(code => code.Code == barcode && code.VariantId == line.VariantId)));
        }

        if (filter.PaymentKind is { } kind)
        {
            var receipts = OriginalReceipts(context);
            invoices = invoices.Where(invoice => receipts.Any(receipt => receipt.InvoiceId == invoice.Id
                && receipt.PaymentMethodKindSnapshot == kind));
        }

        return Result<IQueryable<SaleInvoice>>.Success(invoices);
    }

    private static IOrderedQueryable<SaleInvoice> Order(IQueryable<SaleInvoice> invoices) =>
        invoices.OrderByDescending(invoice => invoice.PostedAtUtc).ThenByDescending(invoice => invoice.Id);
}
