using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Application.Stock;
using Elmahata.Application.Suppliers;
using Elmahata.Domain.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>
/// Posts partial or full returns against a posted purchase invoice following ADR-0007
/// lock ordering: Inventory/Serials -> Supplier Balance -> Document Numbering.
/// </summary>
public sealed class PurchaseReturnService
{
    private readonly IAppDbContext _context;
    private readonly IStockService _stock;
    private readonly SupplierLedgerWriter _ledger;
    private readonly SupplierPaymentShiftLock _paymentShifts;
    private readonly IDocumentNumberService _numbers;
    private readonly IActivityLogger _activity;
    private readonly IClock _clock;

    public PurchaseReturnService(
        IAppDbContext context,
        IStockService stock,
        SupplierLedgerWriter ledger,
        SupplierPaymentShiftLock paymentShifts,
        IDocumentNumberService numbers,
        IActivityLogger activity,
        IClock clock)
    {
        _context = context;
        _stock = stock;
        _ledger = ledger;
        _paymentShifts = paymentShifts;
        _numbers = numbers;
        _activity = activity;
        _clock = clock;
    }

    public async Task<Result<PurchaseReturnDetails>> CreateAsync(
        CreatePurchaseReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var reason = NormalizeOptional(request.Reason);
        if (reason is null)
        {
            return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.ReasonRequired);
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.NoLines);
        }

        if (request.Lines.Select(line => line.PurchaseInvoiceLineId).Distinct().Count() != request.Lines.Count)
        {
            return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.DuplicateLine);
        }

        var invoice = await _context.PurchaseInvoices
            .Include(item => item.Branch)
            .Include(item => item.Supplier)
            .Include(item => item.Lines)
                .ThenInclude(line => line.Variant)
                    .ThenInclude(variant => variant.Product)
            .SingleOrDefaultAsync(item => item.Id == request.PurchaseInvoiceId, cancellationToken);

        if (invoice is null)
        {
            return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.InvoiceNotFound);
        }

        if (invoice.Status == PurchaseInvoiceStatus.Cancelled)
        {
            return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.InvoiceCancelled);
        }

        var invoiceLinesById = invoice.Lines.ToDictionary(line => line.Id);
        var requestedUnitIds = new List<long>();
        var preparedLines = new List<PreparedLine>(request.Lines.Count);

        foreach (var reqLine in request.Lines)
        {
            if (!invoiceLinesById.TryGetValue(reqLine.PurchaseInvoiceLineId, out var invoiceLine))
            {
                return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.LineNotFound);
            }

            var returnable = PurchaseCalculator.ReturnableQuantity(
                invoiceLine.Quantity,
                invoiceLine.ReturnedQuantity);

            if (reqLine.Quantity <= 0 || reqLine.Quantity > returnable)
            {
                return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.QuantityExceeded);
            }

            var location = reqLine.Location ?? invoiceLine.Location;
            if (location is not (StockLocation.Goods or StockLocation.Storage))
            {
                return Result<PurchaseReturnDetails>.Failure(StockErrors.InvalidLocation);
            }

            IReadOnlyList<long> unitIds = [];
            if (invoiceLine.Variant.Product.IsSerialTracked)
            {
                if (reqLine.ProductUnitIds is null
                    || reqLine.ProductUnitIds.Count != reqLine.Quantity
                    || reqLine.ProductUnitIds.Distinct().Count() != reqLine.Quantity)
                {
                    return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.SerialUnitsRequired);
                }

                unitIds = reqLine.ProductUnitIds;
                requestedUnitIds.AddRange(unitIds);
            }
            else if (reqLine.ProductUnitIds is { Count: > 0 })
            {
                return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.SerialUnitsNotAllowed);
            }

            var lineTotal = PurchaseCalculator.LineTotal(reqLine.Quantity, invoiceLine.UnitCost);
            preparedLines.Add(new PreparedLine(invoiceLine, location, reqLine.Quantity, lineTotal, unitIds));
        }

        var unitsById = requestedUnitIds.Count == 0
            ? new Dictionary<long, ProductUnit>()
            : await _context.ProductUnits
                .IgnoreQueryFilters()
                .Where(unit => requestedUnitIds.Contains(unit.Id))
                .ToDictionaryAsync(unit => unit.Id, cancellationToken);

        foreach (var prepared in preparedLines)
        {
            foreach (var unitId in prepared.UnitIds)
            {
                if (!unitsById.TryGetValue(unitId, out var unit)
                    || unit.PurchaseLineId != prepared.InvoiceLine.Id
                    || unit.BranchId != invoice.BranchId
                    || unit.Status != ProductUnitStatus.InStock)
                {
                    return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.UnitUnavailable);
                }
            }
        }

        var total = PurchaseCalculator.InvoiceTotal(preparedLines.Select(line => line.LineTotal));
        var refundAmount = Money.Round2(request.RefundAmount);

        if (refundAmount > total)
        {
            return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.RefundExceedsTotal);
        }

        PaymentMethodKind paymentMethodKind = default;
        if (refundAmount > 0m)
        {
            if (request.PaymentMethodId is not { } methodId)
            {
                return Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.PaymentMethodRequired);
            }

            var method = await _context.PaymentMethods
                .AsNoTracking()
                .Where(item => item.Id == methodId)
                .Select(item => new { item.Id, item.IsActive, item.Kind })
                .SingleOrDefaultAsync(cancellationToken);

            if (method is null)
            {
                return Result<PurchaseReturnDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodNotFound);
            }

            if (!method.IsActive)
            {
                return Result<PurchaseReturnDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodInactive);
            }

            paymentMethodKind = method.Kind;
        }

        var now = _clock.UtcNow;
        var returnDateUtc = request.ReturnDateUtc ?? now;

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            if (refundAmount > 0m
                && await _paymentShifts.CheckOpenAsync(invoice.BranchId, request.ShiftId, cancellationToken) is { } shiftError)
            {
                return Result<PurchaseReturnDetails>.Failure(shiftError);
            }

            var purchaseReturn = new PurchaseReturn
            {
                Number = $"TMP-{Guid.NewGuid():N}"[..20],
                BranchId = invoice.BranchId,
                PurchaseInvoiceId = invoice.Id,
                SupplierId = invoice.SupplierId,
                ReturnDateUtc = returnDateUtc,
                Total = total,
                Reason = reason,
            };

            var linePairs = new List<(PreparedLine Prepared, PurchaseReturnLine Entity)>(preparedLines.Count);
            foreach (var prepared in preparedLines)
            {
                prepared.InvoiceLine.ReturnedQuantity += prepared.Quantity;

                var returnLine = new PurchaseReturnLine
                {
                    PurchaseInvoiceLineId = prepared.InvoiceLine.Id,
                    VariantId = prepared.InvoiceLine.VariantId,
                    Location = prepared.Location,
                    Quantity = prepared.Quantity,
                    UnitCost = prepared.InvoiceLine.UnitCost,
                    LineTotal = prepared.LineTotal,
                };

                foreach (var unitId in prepared.UnitIds)
                {
                    returnLine.Units.Add(new PurchaseReturnUnit { ProductUnitId = unitId });
                }

                purchaseReturn.Lines.Add(returnLine);
                linePairs.Add((prepared, returnLine));
            }

            _context.PurchaseReturns.Add(purchaseReturn);
            await _context.SaveChangesAsync(cancellationToken);

            // Lock order 1 (ADR-0007): Inventory / Serials out.
            foreach (var group in linePairs
                .Where(pair => !pair.Prepared.InvoiceLine.Variant.Product.IsSerialTracked)
                .GroupBy(pair => pair.Entity.Location))
            {
                var stockLines = group
                    .Select(pair => new StockLine(pair.Entity.VariantId, pair.Entity.Quantity, pair.Entity.UnitCost))
                    .ToList();

                var moved = await _stock.MoveAsync(
                    new StockMoveRequest(invoice.BranchId, StockMovementType.PurchaseReturnOut, group.Key, stockLines)
                    {
                        SourceType = DocumentType.PurchaseReturn,
                        SourceId = purchaseReturn.Id,
                        ShiftId = request.ShiftId,
                        Reason = reason,
                    },
                    cancellationToken);

                if (moved.IsFailure)
                {
                    return Result<PurchaseReturnDetails>.Failure(moved.Error);
                }
            }

            var serialUnits = requestedUnitIds.Select(id => unitsById[id]).ToList();
            foreach (var group in serialUnits.GroupBy(unit => unit.Location))
            {
                var unitStockLines = group
                    .Select(unit => new StockLine(unit.VariantId, 1, unit.UnitCost) { Unit = unit })
                    .ToList();

                var moved = await _stock.MoveAsync(
                    new StockMoveRequest(invoice.BranchId, StockMovementType.PurchaseReturnOut, group.Key, unitStockLines)
                    {
                        SourceType = DocumentType.PurchaseReturn,
                        SourceId = purchaseReturn.Id,
                        ShiftId = request.ShiftId,
                        Reason = reason,
                    },
                    cancellationToken);

                if (moved.IsFailure)
                {
                    return Result<PurchaseReturnDetails>.Failure(moved.Error);
                }
            }

            foreach (var unit in serialUnits)
            {
                unit.Status = ProductUnitStatus.ReturnedToSupplier;
            }

            // Lock order 2 (ADR-0007): Supplier Balance.
            await _ledger.PostAsync(
                invoice.SupplierId,
                invoice.BranchId,
                SupplierEntryType.PurchaseReturn,
                total,
                sourceType: DocumentType.PurchaseReturn,
                sourceId: purchaseReturn.Id,
                reason: reason,
                cancellationToken: cancellationToken);

            // Lock order 3 (ADR-0007): Document Numbering (last so failures leave no gaps).
            PaymentMoneyPosting.Preparation? posting = null;
            if (refundAmount > 0m)
            {
                var preparedMoney = await _paymentShifts.PrepareMoneyAsync(invoice.BranchId, request.ShiftId, paymentMethodKind,
                    request.PaymentMethodId!.Value, request.WalletAccountId, SupplierPaymentDirection.FromSupplier, refundAmount,
                    voidPaymentId: null, requestedAtUtc: null, cancellationToken);
                if (preparedMoney.IsFailure)
                {
                    return Result<PurchaseReturnDetails>.Failure(preparedMoney.Error);
                }

                posting = preparedMoney.Value;
            }

            var returnNumber = await _numbers.NextAsync(invoice.BranchId, DocumentType.PurchaseReturn, cancellationToken);
            purchaseReturn.Number = returnNumber.Text;

            SupplierPayment? refundPayment = null;
            if (refundAmount > 0m)
            {
                var refundNumber = await _numbers.NextAsync(invoice.BranchId, DocumentType.SupplierPayment, cancellationToken);
                refundPayment = new SupplierPayment
                {
                    Number = refundNumber.Text,
                    BranchId = invoice.BranchId,
                    SupplierId = invoice.SupplierId,
                    Direction = SupplierPaymentDirection.FromSupplier,
                    PaymentMethodId = request.PaymentMethodId!.Value,
                    PaymentMethodKindSnapshot = paymentMethodKind,
                    Amount = refundAmount,
                    PaidAtUtc = posting?.AtUtc ?? now,
                    ShiftId = request.ShiftId,
                    PurchaseReturnId = purchaseReturn.Id,
                    Reference = NormalizeOptional(request.RefundReference),
                    Notes = reason,
                    Status = SupplierPaymentStatus.Posted,
                };

                _context.SupplierPayments.Add(refundPayment);
                await _context.SaveChangesAsync(cancellationToken);
                if (posting is not null)
                {
                    await _paymentShifts.PostMoneyAsync(posting, refundPayment, SupplierMoneyEvent.Posted, cancellationToken);
                }

                purchaseReturn.RefundPaymentId = refundPayment.Id;

                await _ledger.PostAsync(
                    invoice.SupplierId,
                    invoice.BranchId,
                    SupplierEntryType.Refund,
                    refundAmount,
                    sourceType: DocumentType.SupplierPayment,
                    sourceId: refundPayment.Id,
                    reason: reason,
                    cancellationToken: cancellationToken);
            }

            _activity.Add(new ActivityEntry(
                ActivityActions.PurchaseReturnCreated,
                ActivityEntityTypes.PurchaseReturn,
                purchaseReturn.Id.ToString(CultureInfo.InvariantCulture))
            {
                Reason = reason,
                NewValues = new
                {
                    purchaseReturn.Number,
                    purchaseReturn.PurchaseInvoiceId,
                    purchaseReturn.SupplierId,
                    purchaseReturn.Total,
                    RefundAmount = refundAmount,
                    LineCount = purchaseReturn.Lines.Count,
                },
            });

            if (refundPayment is not null)
            {
                _activity.Add(new ActivityEntry(
                    ActivityActions.SupplierPaymentCreated,
                    ActivityEntityTypes.SupplierPayment,
                    refundPayment.Id.ToString(CultureInfo.InvariantCulture))
                {
                    NewValues = new
                    {
                        refundPayment.Number,
                        refundPayment.BranchId,
                        refundPayment.SupplierId,
                        refundPayment.Direction,
                        refundPayment.Amount,
                        refundPayment.PurchaseReturnId,
                    },
                });
            }

            await _context.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<PurchaseReturnDetails>.Success(new PurchaseReturnDetails(
                purchaseReturn.Id,
                purchaseReturn.Number,
                purchaseReturn.BranchId,
                invoice.Branch.Name,
                invoice.Id,
                invoice.Number,
                invoice.SupplierId,
                invoice.Supplier.Name,
                purchaseReturn.ReturnDateUtc,
                purchaseReturn.Total,
                purchaseReturn.Reason,
                purchaseReturn.RefundPaymentId,
                refundAmount,
                purchaseReturn.CreatedAtUtc,
                linePairs.Select(pair => new PurchaseReturnLineDetails(
                    pair.Entity.Id,
                    pair.Entity.PurchaseInvoiceLineId,
                    pair.Entity.VariantId,
                    pair.Prepared.InvoiceLine.Variant.DisplayName,
                    pair.Entity.Location,
                    pair.Entity.Quantity,
                    pair.Entity.UnitCost,
                    pair.Entity.LineTotal,
                    pair.Prepared.UnitIds
                        .Select(id => unitsById[id])
                        .Select(u => new PurchaseReturnUnitItem(u.Id, u.Serial1, u.Serial2))
                        .ToList())).ToList()));
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record PreparedLine(
        PurchaseInvoiceLine InvoiceLine,
        StockLocation Location,
        int Quantity,
        decimal LineTotal,
        IReadOnlyList<long> UnitIds);
}