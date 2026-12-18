using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Shipping;
using Elmahata.Application.Stock;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

/// <summary>Posts the cashier sale inside the transaction owned by the idempotency filter.</summary>
public sealed class SalePostingService
{
    private const int MaxLines = 100;
    private const decimal MaxLineCost = 99_999_999_999_999.9999m;
    private const string BelowMinimum = "Sales.SellBelowMinPrice";
    private const string BeyondStock = "Sales.SellBeyondStock";

    private static readonly Error InvalidLines = Error.Validation("راجع أصناف الفاتورة والكميات والأجهزة المختارة.");
    private static readonly Error InvalidPricing = Error.Validation("راجع سعر القطعة وقيمة الخصم ورسوم التوصيل.", "sale_pricing_invalid");

    private readonly IAppDbContext _context;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly IActivityLogger _activity;
    private readonly CatalogAccess _access;
    private readonly VariantLookupReader _catalog;
    private readonly SaleShiftResolver _shifts;
    private readonly SaleStockReader _stockReader;
    private readonly IStockService _stock;
    private readonly SalePostingPayments _payments;
    private readonly SaleRefundWriter _refunds;
    private readonly IDocumentNumberService _numbers;
    private readonly CashierPromotionPricing _pricing;
    private readonly ShippingQuoteService _shipping;
    private readonly SaleShipmentWriter _shipments;

    public SalePostingService(
        IAppDbContext context,
        ICurrentUser user,
        IClock clock,
        IActivityLogger activity,
        CatalogAccess access,
        VariantLookupReader catalog,
        SaleShiftResolver shifts,
        SaleStockReader stockReader,
        IStockService stock,
        SalePostingPayments payments,
        SaleRefundWriter refunds,
        IDocumentNumberService numbers, CashierPromotionPricing pricing, ShippingQuoteService shipping, SaleShipmentWriter shipments)
    {
        _context = context;
        _user = user;
        _clock = clock;
        _activity = activity;
        _access = access;
        _catalog = catalog;
        _shifts = shifts;
        _stockReader = stockReader;
        _stock = stock;
        _payments = payments;
        _refunds = refunds;
        _numbers = numbers;
        _pricing = pricing;
        _shipping = shipping;
        _shipments = shipments;
    }

    public Task<Result<SalePostingResult>> PostAsync(PostSaleRequest request, CancellationToken cancellationToken) =>
        PostAsync(request, exchange: null, cancellationToken);

    internal Task<Result<SalePostingResult>> PostReplacementAsync(
        PostSaleRequest request, ExchangePosting exchange, CancellationToken cancellationToken) =>
        PostAsync(request, exchange, cancellationToken);

    private async Task<Result<SalePostingResult>> PostAsync(
        PostSaleRequest request, ExchangePosting? exchange, CancellationToken cancellationToken)
    {
        var lines = request.Lines.OfType<PostSaleLineRequest>().ToArray();
        if (lines.Length is 0 or > MaxLines || lines.Length != request.Lines.Count
            || lines.Any(line => line.VariantId <= 0 || line.Quantity is <= 0 or > 1_000_000
                || line.ExpectedCatalogUnitPrice is null))
        {
            return Fail(InvalidLines);
        }

        if (request.ExpectedTotal is null or < 0m)
        {
            return Fail(InvalidPricing);
        }

        if (request.Delivery is { } delivery && (request.CustomerId is null
            || string.IsNullOrWhiteSpace(delivery.RecipientName) || string.IsNullOrWhiteSpace(delivery.City)
            || string.IsNullOrWhiteSpace(delivery.Address)
            || !EgyptianPhone.TryNormalize(delivery.RecipientPhone, out _)))
        {
            return Fail(Error.Validation("التوصيل يحتاج إلى عميل معروف ورقم هاتف صحيح للمستلم."));
        }

        int cashier = _user.UserId ?? throw new InvalidOperationException("A cashier must be signed in.");
        var openShift = await _shifts.AcquireAsync(cashier, request.MachineKey, cancellationToken);
        if (openShift.IsFailure)
        {
            return Fail(openShift.Error);
        }

        var shift = openShift.Value;
        if (exchange is not null && exchange.Return.ShiftId != shift.Id)
        {
            return Fail(Error.Conflict("وردية الفاتورة البديلة تختلف عن وردية المرتجع."));
        }

        var lockedStock = await _stockReader.LockAsync(shift.BranchId, lines, cancellationToken);
        if (lockedStock.IsFailure)
        {
            return Fail(lockedStock.Error);
        }

        int[] ids = [.. lines.Select(line => line.VariantId).Distinct()];
        var variants = await _catalog.Sellable().Where(variant => ids.Contains(variant.Id))
            .Include(variant => variant.Product).ToDictionaryAsync(variant => variant.Id, cancellationToken);
        if (variants.Count != ids.Length)
        {
            return Fail(StockErrors.VariantNotFound);
        }

        var shipping = exchange?.Shipping;
        if (exchange is null)
        {
            var resolved = await _shipping.ForSaleAsync(shift.BranchId, request.Delivery is not null,
                request.Delivery?.Shipping, lockForPosting: true, cancellationToken);
            if (resolved.IsFailure)
            {
                return Fail(resolved.Error);
            }

            shipping = resolved.Value.Quote;
        }

        var campaignIds = exchange?.LockedCampaignIds ??
            await _pricing.LockAsync(shift.BranchId, ids, original: null, cancellationToken);
        bool catalogChanged = lines.Any(line => variants[line.VariantId].SalePrice != line.ExpectedCatalogUnitPrice);
        var priceInputs = lines.Select(line =>
        {
            var variant = variants[line.VariantId];
            decimal? manual = line.ChargedUnitPrice == line.ExpectedCatalogUnitPrice ? null : line.ChargedUnitPrice;
            if (line.ExpectedCatalogUnitPrice != variant.SalePrice && manual > variant.SalePrice)
            {
                manual = null;
            }

            return new CashierPriceInput(variant.Id, line.Quantity, variant.SalePrice, variant.MinSalePrice, manual);
        }).ToArray();
        var priced = await _pricing.QuoteAsync(shift.BranchId, request.CustomerId, priceInputs, request.DiscountInput,
            request.DiscountMode, shipping?.Amount ?? 0m, catalogChanged, campaignIds, cancellationToken);
        if (priced.IsFailure)
        {
            return Fail(priced.Error);
        }

        var quote = priced.Value;
        var pricing = quote.Pricing;
        var prices = quote.Prices;
        bool changedQuote = request.ExpectedQuoteFingerprint is { } expected
            ? !string.Equals(expected, quote.Fingerprint, StringComparison.Ordinal)
            : quote.Promotions.Length > 0;
        bool changedShipping = shipping is not null && shipping.RateId != request.Delivery?.Shipping?.ExpectedRateId;
        if (catalogChanged || changedQuote || changedShipping || request.ExpectedTotal != pricing.Total)
        {
            return Result<SalePostingResult>.Success(SalePostingResult.Reprice(quote, shipping));
        }

        string? priceReason = Clean(request.PriceOverrideReason);
        if (pricing.Lines.Any(line => line.IsBelowMinimum))
        {
            if (!await _access.HasAsync(BelowMinimum, cancellationToken))
            {
                return Fail(Error.Forbidden("البيع تحت الحد الأدنى يحتاج إلى صلاحية."));
            }

            if (priceReason is null)
            {
                return Fail(Error.Validation("اكتب سبب البيع تحت الحد الأدنى."));
            }
        }

        string? stockReason = Clean(request.NegativeStockReason);
        bool allowNegative = stockReason is not null && await _access.HasAsync(BeyondStock, cancellationToken);
        var details = await BuildLinesAsync(lines, variants, lockedStock.Value, pricing, prices,
            priceReason, stockReason, allowNegative, cancellationToken);
        if (details.IsFailure)
        {
            return Fail(details.Error);
        }

        Customer? customer = null;
        if (request.CustomerId is int customerId)
        {
            customer = await _context.Customers.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == customerId && item.IsActive, cancellationToken);
            if (customer is null)
            {
                return Fail(Error.NotFound("العميل النشط غير موجود."));
            }
        }

        var receipts = await _payments.LoadAsync(request.Payments, cancellationToken);
        if (receipts.IsFailure)
        {
            return Fail(receipts.Error);
        }

        var balance = await _payments.LockBalanceAsync(customer?.Id, shift.BranchId, cancellationToken);
        decimal opening = balance?.Balance ?? 0m;
        decimal offset = exchange is null ? 0m : SaleSettlement.CalculateExchange(exchange.Return.TotalCredit, pricing.Total).Offset;
        InvoiceSettlement settlement;
        try
        {
            settlement = SaleSettlement.CalculateInvoice(
                pricing.Total, receipts.Value.Select(receipt => receipt.Request.Amount),
                customer is not null, request.Delivery is not null,
                exchangeOffset: offset, accountCreditToUse: request.AccountCreditToUse,
                accountBalanceBeforeSale: exchange?.BalanceBeforeReturn ?? opening);
            if (customer is not null)
            {
                // Validate the intermediate sale entry too, before anything is saved.
                _ = CustomerLedgerRules.NextBalance(opening, pricing.Total);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Fail(SalePostingPayments.InvalidPayments);
        }

        if (exchange is not null && SaleRefundWriter.CheckRefund(exchange.Return.TotalCredit, offset,
            customer is null ? null : opening + pricing.Total - settlement.Paid - (shipping is null ? 0m : settlement.Due),
            exchange.Refund?.Request.Amount ?? 0m) is { } refundError)
        {
            return Fail(refundError);
        }

        var invoice = BuildInvoice(request, cashier, shift, customer, pricing, settlement, priceReason, shipping);
        foreach (var line in details.Value)
        {
            invoice.Lines.Add(line.Entity);
        }

        _context.SaleInvoices.Add(invoice);
        await _context.SaveChangesAsync(cancellationToken);

        await _pricing.SaveAsync(invoice, quote, cancellationToken);

        var moves = details.Value.SelectMany(ToStockLines).ToArray();
        var moved = await _stock.MoveAsync(new StockMoveRequest(
            shift.BranchId, StockMovementType.SaleOut, StockLocation.Goods, moves)
        {
            SourceType = DocumentType.SaleInvoice,
            SourceId = invoice.Id,
            ShiftId = shift.Id,
            Reason = stockReason,
            AllowBeyondStock = allowNegative,
        }, cancellationToken);

        if (moved.IsFailure)
        {
            return Fail(moved.Error);
        }

        foreach (var line in details.Value)
        {
            RecordUnits(line, invoice.PostedAtUtc);
        }

        var moneyLines = receipts.Value.Select(d => SalePostingPayments.MoneyLine(d, CustomerPaymentDirection.Receipt)).ToList();
        if (exchange?.Refund is { } refundDraft)
        {
            moneyLines.Add(SalePostingPayments.MoneyLine(refundDraft, CustomerPaymentDirection.Refund));
        }

        var postings = await _payments.Money.PrepareBatchAsync(shift, moneyLines, cancellationToken);
        if (postings.IsFailure)
        {
            return Fail(postings.Error);
        }

        // Numbering is acquired last. Failure at any stage rolls back stock, documents and the key.
        invoice.Number = (await _numbers.NextAsync(shift.BranchId, DocumentType.SaleInvoice, cancellationToken)).Text;
        if (exchange is not null)
        {
            exchange.Return.Number = (await _numbers.NextAsync(shift.BranchId, DocumentType.SaleReturn, cancellationToken)).Text;
        }

        var shippingNumber = shipping is null ? null
            : (await _numbers.NextAsync(shift.BranchId, DocumentType.ShippingOrder, cancellationToken)).Text;
        var linked = exchange is null ? null : await LinkExchangeAsync(exchange, invoice, cancellationToken);
        var written = await _payments.WriteAsync(invoice, receipts.Value, balance, postings.Value, cancellationToken, linked?.Id);
        CustomerPayment? refund = null;
        if (linked is not null && exchange is { Refund: not null })
        {
            var refundBalance = await _payments.LockBalanceAsync(invoice.CustomerId, invoice.BranchId, cancellationToken);
            refund = await _refunds.WriteAsync(exchange.Return, exchange.Refund, refundBalance, linked.Id,
                postings.Value[^1], cancellationToken);
        }
        var shipment = shipping is null ? null
            : await _shipments.CreateAsync(invoice, shipping, shippingNumber!, written.Balance, cancellationToken);

        _activity.Add(new ActivityEntry(
            ActivityActions.SaleInvoicePosted, ActivityEntityTypes.SaleInvoice, invoice.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(cashier, shift.BranchId),
            NewValues = new
            {
                invoice.Number,
                invoice.Total,
                invoice.DueAtPosting,
                invoice.ShippingRateId,
                BelowMinimumLines = details.Value.Where(line => line.Entity.BelowMinimumReason != null)
                    .Select(line => line.Entity.LineNo).ToArray(),
            },
            Reason = pricing.Lines.Any(line => line.IsBelowMinimum) ? priceReason : null,
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<SalePostingResult>.Success(SalePostingResult.Created(ToPostedSale(invoice, written.Receipts, shipment),
            linked is null ? null : SaleReturnService.ToExchange(linked, invoice, refund?.Amount ?? 0m)));
    }

    private async Task<Exchange> LinkExchangeAsync(
        ExchangePosting posting, SaleInvoice replacement, CancellationToken cancellationToken)
    {
        var ret = posting.Return;
        var exchange = new Exchange
        {
            Number = (await _numbers.NextAsync(ret.BranchId, DocumentType.Exchange, cancellationToken)).Text,
            BranchId = ret.BranchId,
            ShiftId = ret.ShiftId,
            PostedAtUtc = replacement.PostedAtUtc,
            PostedById = ret.PostedById,
            ReturnId = ret.Id,
            ReplacementInvoiceId = replacement.Id,
            OffsetAmount = replacement.ExchangeOffsetAtPosting,
            Reason = ret.Reason,
        };
        _context.Exchanges.Add(exchange);
        await _context.SaveChangesAsync(cancellationToken);
        _activity.Add(new ActivityEntry(
            ActivityActions.ExchangePosted, ActivityEntityTypes.Exchange, exchange.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(ret.PostedById, ret.BranchId),
            Reason = ret.Reason,
            NewValues = new { exchange.Number, exchange.ReturnId, exchange.ReplacementInvoiceId, exchange.OffsetAmount },
        });
        return exchange;
    }

    public async Task<Result<PostedSale>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var invoice = await _context.SaleInvoices.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (invoice is null)
        {
            return Result<PostedSale>.Failure(Error.NotFound("الفاتورة غير موجودة."));
        }

        var receipts = await _context.CustomerPayments.AsNoTracking()
            .Where(item => item.InvoiceId == id && item.Direction == CustomerPaymentDirection.Receipt)
            .OrderBy(item => item.Id).ToListAsync(cancellationToken);
        var shipment = await _shipments.ReadAsync(invoice, cancellationToken);
        return Result<PostedSale>.Success(ToPostedSale(invoice, receipts, shipment));
    }

    private async Task<Result<IReadOnlyList<PreparedLine>>> BuildLinesAsync(
        PostSaleLineRequest[] requests,
        IReadOnlyDictionary<int, ProductVariant> variants,
        LockedSaleStock stock,
        SalePricing pricing,
        SalePriceLine[] prices,
        string? priceReason,
        string? stockReason,
        bool allowNegative,
        CancellationToken cancellationToken)
    {
        int[] ids = [.. variants.Keys];
        string[] scanned = [.. requests.Select(line => Clean(line.ScannedCode)).OfType<string>().Distinct()];
        var codes = await _context.ProductCodes.AsNoTracking()
            .Where(code => ids.Contains(code.VariantId) && code.IsActive
                && (code.IsPrimary || scanned.Contains(code.Code)))
            .ToListAsync(cancellationToken);

        var remaining = stock.Shelves.ToDictionary(item => item.Key, item => (long)item.Value.Quantity - item.Value.Reserved);
        var rows = new List<PreparedLine>(requests.Length);
        for (int index = 0; index < requests.Length; index++)
        {
            var request = requests[index];
            var variant = variants[request.VariantId];
            var product = variant.Product;
            var shelf = stock.Shelves[variant.Id];
            var quote = pricing.Lines[index];
            long[] unitIds = [.. request.ProductUnitIds ?? []];
            if (product.IsSerialTracked ? unitIds.Length != request.Quantity : unitIds.Length > 0)
            {
                return Result<IReadOnlyList<PreparedLine>>.Failure(InvalidLines);
            }

            string? scan = Clean(request.ScannedCode);
            var code = codes.FirstOrDefault(item => item.VariantId == variant.Id && (scan is null
                ? item.IsPrimary
                : string.Equals(item.Code, scan, StringComparison.OrdinalIgnoreCase)));
            if (scan is not null && code is null)
            {
                return Result<IReadOnlyList<PreparedLine>>.Failure(Error.Conflict(
                    "الكود لم يعد نشطًا أو لا يخص الصنف المحدد.", "sale_code_changed"));
            }

            remaining[variant.Id] -= request.Quantity;
            bool shortStock = remaining[variant.Id] < 0L;
            if (shortStock && (!allowNegative || shelf.Reserved > 0 || product.IsSerialTracked
                || remaining[variant.Id] < int.MinValue))
            {
                return Result<IReadOnlyList<PreparedLine>>.Failure(StockErrors.InsufficientStock);
            }

            var units = unitIds.Select(id => stock.Units[id]).OrderBy(unit => unit.Id).ToArray();
            decimal cost = product.IsSerialTracked
                ? units.Sum(unit => unit.UnitCost)
                : (shelf.AverageCost ?? 0m) * request.Quantity;
            if (cost > MaxLineCost)
            {
                return Result<IReadOnlyList<PreparedLine>>.Failure(StockErrors.InvalidCost);
            }

            rows.Add(new PreparedLine(new SaleInvoiceLine
            {
                LineNo = quote.LineNo,
                VariantId = variant.Id,
                CategoryIdAtSale = product.CategoryId,
                ProductNameSnapshot = product.Name,
                VariantLabelSnapshot = variant.DisplayName,
                CodeSnapshot = code?.Code,
                Quantity = request.Quantity,
                CatalogUnitPrice = prices[index].CatalogUnitPrice,
                ChargedUnitPrice = prices[index].ChargedUnitPrice,
                MinimumUnitPriceSnapshot = prices[index].MinimumUnitPrice,
                GrossAmount = quote.GrossAmount,
                LineDiscount = quote.LineDiscount,
                AllocatedInvoiceDiscount = quote.AllocatedInvoiceDiscount,
                NetAmount = quote.NetAmount,
                CostAmount = cost,
                CostUnknown = !product.IsSerialTracked && shelf.AverageCost is null,
                ReturnAllowed = product.ReturnAllowed,
                ReturnDays = product.ReturnDays,
                ExchangeDays = product.ExchangeDays,
                WarrantyDays = product.WarrantyDays,
                PolicyNotes = product.PolicyNotes,
                BelowMinimumReason = quote.IsBelowMinimum ? priceReason : null,
                NegativeStockReason = shortStock ? stockReason : null,
            }, units));
        }

        return Result<IReadOnlyList<PreparedLine>>.Success(rows);
    }

    private SaleInvoice BuildInvoice(
        PostSaleRequest request,
        int cashier,
        Shift shift,
        Customer? customer,
        SalePricing pricing,
        InvoiceSettlement settlement,
        string? priceReason,
        ShippingQuote? shipping)
    {
        var delivery = request.Delivery;
        return new SaleInvoice
        {
            // As with purchase invoices, the temporary number only exists in the uncommitted transaction.
            Number = $"TMP-{Guid.NewGuid():N}"[..20],
            BranchId = shift.BranchId,
            ShiftId = shift.Id,
            PostedAtUtc = shipping?.QuotedAtUtc ?? _clock.UtcNow,
            PostedById = cashier,
            CustomerId = customer?.Id,
            CustomerNameSnapshot = customer?.FullName,
            CustomerPhoneSnapshot = customer?.Phone,
            GrossGoods = pricing.GrossGoods,
            LineDiscountTotal = pricing.LineDiscountTotal,
            InvoiceDiscountTotal = pricing.InvoiceDiscountTotal,
            GoodsNet = pricing.GoodsNet,
            DeliveryFee = pricing.DeliveryFee,
            Total = pricing.Total,
            PaidAtPosting = settlement.Paid,
            ExchangeOffsetAtPosting = settlement.ExchangeOffset,
            UsedAccountCreditAtPosting = settlement.UsedAccountCredit,
            DueAtPosting = settlement.Due,
            DiscountSource = request.DiscountInput > 0m ? SaleDiscountSource.Manual : null,
            DiscountMode = request.DiscountInput > 0m ? request.DiscountMode : null,
            DiscountInput = request.DiscountInput > 0m ? request.DiscountInput : null,
            DiscountReason = request.DiscountInput > 0m ? priceReason : null,
            IsDelivery = delivery is not null,
            RecipientName = Clean(delivery?.RecipientName),
            RecipientPhone = Clean(delivery?.RecipientPhone),
            Governorate = shipping?.GovernorateName,
            ShippingRateId = shipping?.RateId,
            City = Clean(delivery?.City),
            Address = Clean(delivery?.Address),
            PostalCode = Clean(delivery?.PostalCode),
            Notes = Clean(request.Notes),
        };
    }

    private static IEnumerable<StockLine> ToStockLines(PreparedLine line)
    {
        var entity = line.Entity;
        if (line.Units.Length == 0)
        {
            yield return new StockLine(entity.VariantId, entity.Quantity) { SourceLineId = entity.Id };
            yield break;
        }

        foreach (var unit in line.Units)
        {
            yield return new StockLine(entity.VariantId, 1, unit.UnitCost) { SourceLineId = entity.Id, Unit = unit };
        }
    }

    private static void RecordUnits(PreparedLine line, DateTime postedAt)
    {
        if (line.Units.Length == 0)
        {
            return;
        }

        var entity = line.Entity;
        var shares = SaleReturnCalculator.AllocateSerialNet(entity.NetAmount, entity.Quantity, line.Units.Select(unit => unit.Id));
        DateTime? warranty = entity.WarrantyDays is int days ? postedAt.AddDays(days) : null;
        for (int index = 0; index < line.Units.Length; index++)
        {
            var unit = line.Units[index];
            unit.Status = ProductUnitStatus.Sold;
            unit.SaleLineId = entity.Id;
            unit.SoldAtUtc = postedAt;
            unit.WarrantyEndsAtUtc = warranty;
            entity.Units.Add(new SaleLineUnit
            {
                ProductUnitId = unit.Id,
                Serial1Snapshot = unit.Serial1,
                Serial2Snapshot = unit.Serial2,
                ConditionSnapshot = unit.Condition,
                UnitCost = unit.UnitCost,
                NetAmount = shares[index].NetAmount,
                WarrantyEndsAtUtc = warranty,
            });
        }
    }

    private static PostedSale ToPostedSale(SaleInvoice invoice, IReadOnlyList<CustomerPayment> receipts,
        SaleShipment? shipment) => new(
        invoice.Id, invoice.Number, invoice.BranchId, invoice.ShiftId, invoice.CustomerId, invoice.PostedAtUtc,
        invoice.Status, invoice.GoodsNet, invoice.DeliveryFee, invoice.Total, invoice.PaidAtPosting, invoice.DueAtPosting,
        invoice.UsedAccountCreditAtPosting, receipts.Select(receipt => new PostedSalePayment(
            receipt.Id, receipt.Number, receipt.PaymentMethodId, receipt.PaymentMethodNameSnapshot,
            receipt.PaymentMethodKindSnapshot, receipt.Amount)).ToArray(), invoice.ShippingRateId, shipment);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Result<SalePostingResult> Fail(Error error) => Result<SalePostingResult>.Failure(error);

    private sealed record PreparedLine(SaleInvoiceLine Entity, ProductUnit[] Units);
}
