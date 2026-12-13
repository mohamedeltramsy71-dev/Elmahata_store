using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Printing;
using Elmahata.Application.Settings;
using Elmahata.Domain.Printing;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed record SaleDocumentHeader(
    long Id, string Number, int BranchId, string BranchName, string? BranchAddress, string? BranchPhone,
    string CashierName, string? CustomerName, string? CustomerPhone, DateTime PostedAtUtc, SaleInvoiceStatus Status);

public sealed record SaleReceiptLine(
    int LineNo, string ProductName, string Variant, string? Code, int Quantity, decimal UnitPrice,
    decimal LineDiscount, decimal InvoiceDiscount, decimal NetAmount, bool ReturnAllowed,
    int? ReturnDays, int? ExchangeDays, int? WarrantyDays, string? PolicyNotes, IReadOnlyList<SaleDocumentUnit> Units)
{
    public IReadOnlyList<SaleReceiptDiscount> Discounts { get; init; } = [];
}

public sealed record SaleReceiptDiscount(PriceDiscountSource Source, string Title, decimal Amount);

public sealed record SaleDocumentUnit(string Serial1, string? Serial2);

public sealed record SalePrintOptions(string? PrinterName, PrintProfileDetails? Profile);

public sealed record SaleReceipt(
    SaleDocumentHeader Invoice, string StoreName, string? StorePhone, string Currency, decimal GoodsNet,
    decimal DeliveryFee, decimal Total, decimal Paid, decimal Due, decimal UsedAccountCredit, decimal ExchangeOffset,
    IReadOnlyList<SaleReceiptLine> Lines, IReadOnlyList<PostedSalePayment> Payments, SalePrintOptions? Print);

public sealed record SaleWarrantyUnit(string Serial1, string? Serial2, DateTime? WarrantyEndsAtUtc);

public sealed record SaleWarrantyLine(
    int LineNo, string ProductName, string Variant, int Quantity, int? WarrantyDays,
    DateTime? WarrantyEndsAtUtc, string? Terms, IReadOnlyList<SaleWarrantyUnit> Units);

public sealed record SaleWarranty(
    SaleDocumentHeader Invoice, string StoreName, string? StorePhone,
    IReadOnlyList<SaleWarrantyLine> Lines, SalePrintOptions? Print);

public sealed class SaleDocumentReader(
    IAppDbContext context, SettingsReader settings, TerminalPrinterReader terminals, PrintProfileReader profiles)
{
    public async Task<Result<SaleReceipt>> ReceiptAsync(
        long id, int? terminalId, bool includePrint, CancellationToken cancellationToken)
    {
        var invoice = await Invoice(id).SingleOrDefaultAsync(cancellationToken);
        if (invoice is null)
        {
            return Result<SaleReceipt>.Failure(Error.NotFound("الفاتورة غير موجودة."));
        }

        var header = Header(invoice);
        SalePrintOptions? options = null;
        if (includePrint)
        {
            var print = await PrintAsync(invoice.BranchId, terminalId, cancellationToken);
            if (print.IsFailure)
            {
                return Result<SaleReceipt>.Failure(print.Error);
            }

            options = print.Value;
        }

        var store = await settings.ReadAsync(invoice.BranchId, cancellationToken);
        var lines = await Lines(id).Select(line => new SaleReceiptLine(
            line.LineNo, line.ProductNameSnapshot, line.VariantLabelSnapshot, line.CodeSnapshot, line.Quantity,
            line.ChargedUnitPrice, line.LineDiscount, line.AllocatedInvoiceDiscount, line.NetAmount,
            line.ReturnAllowed, line.ReturnDays, line.ExchangeDays, line.WarrantyDays, line.PolicyNotes,
            line.Units.OrderBy(unit => unit.Id).Select(unit =>
                new SaleDocumentUnit(unit.Serial1Snapshot, unit.Serial2Snapshot)).ToList()))
            .ToListAsync(cancellationToken);
        var allocations = await context.DiscountAllocations.AsNoTracking()
            .Where(row => row.Line.Document.SaleInvoiceId == id).OrderBy(row => row.Id)
            .Select(row => new { row.Line.LineNo, Discount = new SaleReceiptDiscount(row.Source, row.TitleSnapshot, row.Amount) })
            .ToListAsync(cancellationToken);
        var byLine = allocations.ToLookup(row => row.LineNo, row => row.Discount);
        var receiptLines = lines.Select(line => line with { Discounts = byLine[line.LineNo].ToArray() }).ToArray();

        var payments = await SaleInvoiceReader.OriginalReceipts(context)
            .Where(payment => payment.InvoiceId == id).OrderBy(payment => payment.Id)
            .Select(payment => new PostedSalePayment(payment.Id, payment.Number, payment.PaymentMethodId,
                payment.PaymentMethodNameSnapshot, payment.PaymentMethodKindSnapshot, payment.Amount))
            .ToListAsync(cancellationToken);

        return Result<SaleReceipt>.Success(new SaleReceipt(header, store.StoreName, store.StorePhone, store.Currency,
            invoice.GoodsNet, invoice.DeliveryFee, invoice.Total, invoice.PaidAtPosting, invoice.DueAtPosting,
            invoice.UsedAccountCreditAtPosting, invoice.ExchangeOffsetAtPosting, receiptLines, payments, options));
    }

    public async Task<Result<SaleWarranty>> WarrantyAsync(
        long id, int? terminalId, bool includePrint, CancellationToken cancellationToken)
    {
        var invoice = await Invoice(id).SingleOrDefaultAsync(cancellationToken);
        if (invoice is null)
        {
            return Result<SaleWarranty>.Failure(Error.NotFound("الفاتورة غير موجودة."));
        }

        SalePrintOptions? options = null;
        if (includePrint)
        {
            var print = await PrintAsync(invoice.BranchId, terminalId, cancellationToken);
            if (print.IsFailure)
            {
                return Result<SaleWarranty>.Failure(print.Error);
            }

            options = print.Value;
        }

        var store = await settings.ReadAsync(invoice.BranchId, cancellationToken);
        var postedAt = invoice.PostedAtUtc;
        var lines = await Lines(id).Where(line => line.WarrantyDays != null)
            .Select(line => new SaleWarrantyLine(
                line.LineNo, line.ProductNameSnapshot, line.VariantLabelSnapshot, line.Quantity, line.WarrantyDays,
                postedAt.AddDays(line.WarrantyDays!.Value), line.PolicyNotes,
                line.Units.OrderBy(unit => unit.Id).Select(unit => new SaleWarrantyUnit(
                    unit.Serial1Snapshot, unit.Serial2Snapshot, unit.WarrantyEndsAtUtc)).ToList()))
            .ToListAsync(cancellationToken);

        return Result<SaleWarranty>.Success(new SaleWarranty(Header(invoice), store.StoreName, store.StorePhone, lines, options));
    }

    private IQueryable<SaleInvoice> Invoice(long id) => context.SaleInvoices.AsNoTracking()
        .Where(invoice => invoice.Id == id).Include(invoice => invoice.Branch).Include(invoice => invoice.PostedBy);

    private static SaleDocumentHeader Header(SaleInvoice invoice) => new(
        invoice.Id, invoice.Number, invoice.BranchId, invoice.Branch.Name, invoice.Branch.Address,
        invoice.Branch.Phone, invoice.PostedBy.FullName, invoice.CustomerNameSnapshot, invoice.CustomerPhoneSnapshot,
        invoice.PostedAtUtc, invoice.Status);

    private IOrderedQueryable<SaleInvoiceLine> Lines(long id) => context.SaleInvoiceLines.AsNoTracking()
        .Where(line => line.InvoiceId == id).OrderBy(line => line.LineNo);

    private async Task<Result<SalePrintOptions>> PrintAsync(
        int branchId, int? terminalId, CancellationToken cancellationToken)
    {
        string? printerName = null;
        if (terminalId is int id)
        {
            var config = await terminals.GetConfigAsync(id, cancellationToken);
            if (config.IsFailure)
            {
                return Result<SalePrintOptions>.Failure(config.Error);
            }

            if (config.Value.BranchId != branchId)
            {
                return Result<SalePrintOptions>.Failure(Error.Validation("اختَر جهاز طباعة في نفس فرع الفاتورة."));
            }

            printerName = config.Value.Receipt?.PrinterName;
            if (config.Value.Receipt is { Profile: not null } receipt)
            {
                return Result<SalePrintOptions>.Success(new(receipt.PrinterName, receipt.Profile));
            }
        }

        var available = await profiles.ListAsync(new PrintProfileListQuery
        {
            BranchId = branchId,
            Kind = PrintKind.Receipt,
        }, cancellationToken);
        return Result<SalePrintOptions>.Success(new(printerName, available.FirstOrDefault(profile => profile.IsDefault && profile.IsActive)));
    }
}
