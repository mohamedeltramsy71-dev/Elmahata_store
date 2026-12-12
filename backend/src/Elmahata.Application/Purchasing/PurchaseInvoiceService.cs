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
/// Posts and cancels purchase invoices following ADR-0007 strict lock ordering:
/// Inventory/Costs -> Supplier Balance -> Document Numbering.
/// </summary>
public sealed class PurchaseInvoiceService
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly IStockService _stock;
    private readonly IProductUnitService _units;
    private readonly ISerialLock _serialLock;
    private readonly SupplierLedgerWriter _ledger;
    private readonly ISupplierBalanceLock _balanceLock;
    private readonly SupplierPaymentShiftLock _paymentShifts;
    private readonly IDocumentNumberService _numbers;
    private readonly IActivityLogger _activity;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public PurchaseInvoiceService(
        IAppDbContext context,
        StockBranchResolver branches,
        IStockService stock,
        IProductUnitService units,
        ISerialLock serialLock,
        SupplierLedgerWriter ledger,
        ISupplierBalanceLock balanceLock,
        SupplierPaymentShiftLock paymentShifts,
        IDocumentNumberService numbers,
        IActivityLogger activity,
        IClock clock,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _stock = stock;
        _units = units;
        _serialLock = serialLock;
        _ledger = ledger;
        _balanceLock = balanceLock;
        _paymentShifts = paymentShifts;
        _numbers = numbers;
        _activity = activity;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<Result<PurchaseInvoiceDetails>> CreateAsync(
        CreatePurchaseInvoiceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Lines is null || request.Lines.Count == 0)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.NoLines);
        }

        var branchResult = await _branches.ResolveAsync(request.BranchId, cancellationToken);
        if (branchResult.IsFailure)
        {
            return Result<PurchaseInvoiceDetails>.Failure(branchResult.Error);
        }

        var branchId = branchResult.Value;

        var supplier = await _context.Suppliers
            .AsNoTracking()
            .Where(item => item.Id == request.SupplierId)
            .Select(item => new { item.Id, item.Name, item.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.SupplierNotFound);
        }

        if (!supplier.IsActive)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.SupplierInactive);
        }

        var variantIds = request.Lines.Select(line => line.VariantId).Distinct().ToList();
        var variants = await _context.ProductVariants
            .Include(variant => variant.Product)
            .Where(variant => variantIds.Contains(variant.Id))
            .ToDictionaryAsync(variant => variant.Id, cancellationToken);

        if (variants.Count != variantIds.Count)
        {
            return Result<PurchaseInvoiceDetails>.Failure(StockErrors.VariantNotFound);
        }

        var preparedLines = new List<PreparedLine>(request.Lines.Count);
        foreach (var line in request.Lines)
        {
            if (line.UnitCost <= 0m)
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.InvalidLineCost);
            }

            if (line.Location is not (StockLocation.Goods or StockLocation.Storage))
            {
                return Result<PurchaseInvoiceDetails>.Failure(StockErrors.InvalidLocation);
            }

            var variant = variants[line.VariantId];
            if (variant.Product.IsSerialTracked)
            {
                if (line.Units is null || line.Units.Count != line.Quantity)
                {
                    return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.SerialUnitsRequired);
                }
            }
            else if (line.Units is { Count: > 0 })
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.SerialUnitsNotAllowed);
            }

            var nextSalePrice = line.NewSalePrice ?? variant.SalePrice;
            var nextMinPrice = line.NewMinSalePrice ?? variant.MinSalePrice;
            if ((line.NewSalePrice.HasValue || line.NewMinSalePrice.HasValue) && nextSalePrice < nextMinPrice)
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.InvalidSalePrice);
            }

            var roundedUnitCost = Money.Round4(line.UnitCost);
            var lineTotal = PurchaseCalculator.LineTotal(line.Quantity, roundedUnitCost);
            preparedLines.Add(new PreparedLine(line, variant, roundedUnitCost, lineTotal));
        }

        var total = PurchaseCalculator.InvoiceTotal(preparedLines.Select(item => item.LineTotal));
        var paidAtCreation = Money.Round2(request.PaidAtCreation);

        if (paidAtCreation > total)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.PaidExceedsTotal);
        }

        string? paymentMethodName = null;
        PaymentMethodKind paymentMethodKind = default;
        if (paidAtCreation > 0m)
        {
            if (request.PaymentMethodId is not { } methodId)
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodRequired);
            }

            var method = await _context.PaymentMethods
                .AsNoTracking()
                .Where(item => item.Id == methodId)
                .Select(item => new { item.Id, item.Name, item.IsActive, item.Kind })
                .SingleOrDefaultAsync(cancellationToken);

            if (method is null)
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodNotFound);
            }

            if (!method.IsActive)
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodInactive);
            }

            paymentMethodName = method.Name;

            paymentMethodKind = method.Kind;
        }

        var branchName = await _context.Branches
            .AsNoTracking()
            .Where(branch => branch.Id == branchId)
            .Select(branch => branch.Name)
            .SingleAsync(cancellationToken);

        var now = _clock.UtcNow;
        var invoiceDateUtc = request.InvoiceDateUtc ?? now;

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            if (paidAtCreation > 0m
                && await _paymentShifts.CheckOpenAsync(branchId, request.ShiftId, cancellationToken) is { } shiftError)
            {
                return Result<PurchaseInvoiceDetails>.Failure(shiftError);
            }

            // Insert invoice & lines with a temporary unique number so we get IDs before locking sequences.
            var invoice = new PurchaseInvoice
            {
                Number = $"TMP-{Guid.NewGuid():N}"[..20],
                BranchId = branchId,
                SupplierId = supplier.Id,
                SupplierInvoiceNo = NormalizeOptional(request.SupplierInvoiceNo),
                InvoiceDateUtc = invoiceDateUtc,
                Total = total,
                PaidAtCreation = paidAtCreation,
                PaymentMethodId = paidAtCreation > 0m ? request.PaymentMethodId : null,
                Status = PurchaseInvoiceStatus.Posted,
                Notes = NormalizeOptional(request.Notes),
            };

            var linePairs = new List<(PreparedLine Prepared, PurchaseInvoiceLine Entity)>(preparedLines.Count);
            foreach (var item in preparedLines)
            {
                var lineEntity = new PurchaseInvoiceLine
                {
                    VariantId = item.Variant.Id,
                    Location = item.Request.Location,
                    Quantity = item.Request.Quantity,
                    UnitCost = item.UnitCost,
                    LineTotal = item.LineTotal,
                    AppliedSalePrice = item.Request.NewSalePrice.HasValue ? Money.Round2(item.Request.NewSalePrice.Value) : null,
                    AppliedMinSalePrice = item.Request.NewMinSalePrice.HasValue ? Money.Round2(item.Request.NewMinSalePrice.Value) : null,
                    Notes = NormalizeOptional(item.Request.Notes),
                };
                invoice.Lines.Add(lineEntity);
                linePairs.Add((item, lineEntity));
            }

            _context.PurchaseInvoices.Add(invoice);
            await _context.SaveChangesAsync(cancellationToken);

            // Acquire serial keys before the first stock movement, including on mixed purchases.
            await _serialLock.LockAsync(preparedLines
                .Where(item => item.Variant.Product.IsSerialTracked)
                .SelectMany(item => item.Request.Units!)
                .SelectMany(unit => new[] { unit.Serial1, unit.Serial2 })
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => SerialNumber.Normalize(value!)), cancellationToken);

            // Inventory and cost locks follow the serial keys.
            foreach (var group in linePairs.Where(pair => !pair.Prepared.Variant.Product.IsSerialTracked)
                .GroupBy(pair => pair.Entity.Location))
            {
                var stockLines = group
                    .Select(pair => new StockLine(pair.Entity.VariantId, pair.Entity.Quantity, pair.Entity.UnitCost))
                    .ToList();

                var moved = await _stock.MoveAsync(
                    new StockMoveRequest(branchId, StockMovementType.PurchaseIn, group.Key, stockLines)
                    {
                        SourceType = DocumentType.PurchaseInvoice,
                        SourceId = invoice.Id,
                        ShiftId = request.ShiftId,
                    },
                    cancellationToken);

                if (moved.IsFailure)
                {
                    return Result<PurchaseInvoiceDetails>.Failure(moved.Error);
                }
            }

            foreach (var group in linePairs.Where(pair => pair.Prepared.Variant.Product.IsSerialTracked)
                .GroupBy(pair => pair.Entity.Location))
            {
                var unitEntries = group
                    .SelectMany(pair => pair.Prepared.Request.Units!.Select(unit => new UnitEntry(
                        pair.Entity.VariantId,
                        unit.Serial1,
                        unit.Serial2,
                        unit.Condition,
                        pair.Entity.UnitCost)
                    {
                        ConditionNotes = unit.ConditionNotes,
                        PurchaseLineId = pair.Entity.Id,
                        WarrantyEndsAtUtc = unit.WarrantyEndsAtUtc,
                    }))
                    .ToList();

                var registered = await _units.RegisterAsync(
                    new RegisterUnitsRequest(branchId, StockMovementType.PurchaseIn, group.Key, unitEntries)
                    {
                        SourceType = DocumentType.PurchaseInvoice,
                        SourceId = invoice.Id,
                        ShiftId = request.ShiftId,
                    },
                    cancellationToken);

                if (registered.IsFailure)
                {
                    return Result<PurchaseInvoiceDetails>.Failure(registered.Error);
                }
            }

            // Apply optional sale price updates on variants.
            foreach (var (prepared, entity) in linePairs)
            {
                if (entity.AppliedSalePrice.HasValue)
                {
                    prepared.Variant.SalePrice = entity.AppliedSalePrice.Value;
                }

                if (entity.AppliedMinSalePrice.HasValue)
                {
                    prepared.Variant.MinSalePrice = entity.AppliedMinSalePrice.Value;
                }
            }

            // Lock order 2 (ADR-0007): Supplier Balance.
            await _ledger.PostAsync(
                supplier.Id,
                branchId,
                SupplierEntryType.PurchaseInvoice,
                total,
                sourceType: DocumentType.PurchaseInvoice,
                sourceId: invoice.Id,
                cancellationToken: cancellationToken);

            // Lock order 3 (ADR-0007): Document Numbering (last so failures never leave gaps).
            PaymentMoneyPosting.Preparation? posting = null;
            if (paidAtCreation > 0m)
            {
                var preparedMoney = await _paymentShifts.PrepareMoneyAsync(branchId, request.ShiftId, paymentMethodKind,
                    request.PaymentMethodId!.Value, request.WalletAccountId, SupplierPaymentDirection.ToSupplier, paidAtCreation,
                    voidPaymentId: null, requestedAtUtc: null, cancellationToken);
                if (preparedMoney.IsFailure)
                {
                    return Result<PurchaseInvoiceDetails>.Failure(preparedMoney.Error);
                }

                posting = preparedMoney.Value;
            }

            var invoiceNumber = await _numbers.NextAsync(branchId, DocumentType.PurchaseInvoice, cancellationToken);
            invoice.Number = invoiceNumber.Text;

            SupplierPayment? payment = null;
            if (paidAtCreation > 0m)
            {
                var paymentNumber = await _numbers.NextAsync(branchId, DocumentType.SupplierPayment, cancellationToken);
                payment = new SupplierPayment
                {
                    Number = paymentNumber.Text,
                    BranchId = branchId,
                    SupplierId = supplier.Id,
                    Direction = SupplierPaymentDirection.ToSupplier,
                    PaymentMethodId = request.PaymentMethodId!.Value,
                    PaymentMethodKindSnapshot = paymentMethodKind,
                    Amount = paidAtCreation,
                    PaidAtUtc = posting?.AtUtc ?? now,
                    ShiftId = request.ShiftId,
                    PurchaseInvoiceId = invoice.Id,
                    Reference = NormalizeOptional(request.PaymentReference),
                    Notes = invoice.Notes,
                    Status = SupplierPaymentStatus.Posted,
                };
                _context.SupplierPayments.Add(payment);
                await _context.SaveChangesAsync(cancellationToken);
                if (posting is not null)
                {
                    await _paymentShifts.PostMoneyAsync(posting, payment, SupplierMoneyEvent.Posted, cancellationToken);
                }

                invoice.SupplierPaymentId = payment.Id;

                await _ledger.PostAsync(
                    supplier.Id,
                    branchId,
                    SupplierEntryType.Payment,
                    paidAtCreation,
                    sourceType: DocumentType.SupplierPayment,
                    sourceId: payment.Id,
                    cancellationToken: cancellationToken);
            }

            _activity.Add(new ActivityEntry(
                ActivityActions.PurchaseInvoiceCreated,
                ActivityEntityTypes.PurchaseInvoice,
                invoice.Id.ToString(CultureInfo.InvariantCulture))
            {
                NewValues = new
                {
                    invoice.Number,
                    invoice.BranchId,
                    invoice.SupplierId,
                    invoice.Total,
                    invoice.PaidAtCreation,
                    LineCount = invoice.Lines.Count,
                },
            });

            if (payment is not null)
            {
                _activity.Add(new ActivityEntry(
                    ActivityActions.SupplierPaymentCreated,
                    ActivityEntityTypes.SupplierPayment,
                    payment.Id.ToString(CultureInfo.InvariantCulture))
                {
                    NewValues = new
                    {
                        payment.Number,
                        payment.BranchId,
                        payment.SupplierId,
                        payment.Amount,
                        payment.PaymentMethodId,
                        payment.PurchaseInvoiceId,
                    },
                });
            }

            await _context.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<PurchaseInvoiceDetails>.Success(new PurchaseInvoiceDetails(
                invoice.Id,
                invoice.Number,
                invoice.BranchId,
                branchName,
                invoice.SupplierId,
                supplier.Name,
                invoice.SupplierInvoiceNo,
                invoice.InvoiceDateUtc,
                invoice.Total,
                invoice.PaidAtCreation,
                invoice.PaymentMethodId,
                paymentMethodName,
                invoice.SupplierPaymentId,
                invoice.Status,
                invoice.CancelledAtUtc,
                invoice.CancelReason,
                invoice.Notes,
                invoice.CreatedAtUtc,
                linePairs.Select(pair => new PurchaseInvoiceLineDetails(
                    pair.Entity.Id,
                    pair.Entity.VariantId,
                    pair.Prepared.Variant.DisplayName,
                    pair.Entity.Location,
                    pair.Entity.Quantity,
                    pair.Entity.UnitCost,
                    pair.Entity.LineTotal,
                    pair.Entity.ReturnedQuantity,
                    pair.Entity.AppliedSalePrice,
                    pair.Entity.AppliedMinSalePrice,
                    pair.Entity.Notes)).ToList()));
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<Result<PurchaseInvoiceDetails>> CancelAsync(
        long id,
        CancelPurchaseInvoiceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var reason = NormalizeOptional(request.Reason);
        if (reason is null)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.CancelReasonRequired);
        }

        var invoice = await _context.PurchaseInvoices
            .Include(item => item.Branch)
            .Include(item => item.Supplier)
            .Include(item => item.PaymentMethod)
            .Include(item => item.Lines)
                .ThenInclude(line => line.Variant)
                    .ThenInclude(variant => variant.Product)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (invoice is null)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.NotFound);
        }

        if (invoice.Status == PurchaseInvoiceStatus.Cancelled)
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.AlreadyCancelled);
        }

        if (invoice.Lines.Any(line => line.ReturnedQuantity > 0))
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.HasReturns);
        }

        var lineIds = invoice.Lines.Select(line => line.Id).ToList();
        var serialLines = invoice.Lines.Where(line => line.Variant.Product.IsSerialTracked).ToList();
        var serialUnits = serialLines.Count == 0
            ? new List<ProductUnit>()
            : await _context.ProductUnits
                .IgnoreQueryFilters()
                .Where(unit => unit.PurchaseLineId.HasValue && lineIds.Contains(unit.PurchaseLineId.Value))
                .ToListAsync(cancellationToken);

        var expectedSerialCount = serialLines.Sum(line => line.Quantity);
        if (serialUnits.Count != expectedSerialCount
            || serialUnits.Any(unit => unit.Status != ProductUnitStatus.InStock || unit.BranchId != invoice.BranchId))
        {
            return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.UnitUnavailable);
        }

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            bool financeActive = await _paymentShifts.IsFinanceActiveAsync(invoice.BranchId, cancellationToken);
            if (invoice.SupplierPaymentId is long originalPaymentId)
            {
                var paymentShift = await _context.SupplierPayments.IgnoreQueryFilters().AsNoTracking()
                    .Where(payment => payment.Id == originalPaymentId)
                    .Select(payment => payment.ShiftId).SingleOrDefaultAsync(cancellationToken);
                if (financeActive)
                {
                    if (await _paymentShifts.CheckOpenAsync(invoice.BranchId, request.ShiftId, cancellationToken) is { } shiftError)
                    {
                        return Result<PurchaseInvoiceDetails>.Failure(shiftError);
                    }
                }
                else
                {
                    await _paymentShifts.LockForReversalAsync(paymentShift, cancellationToken);
                }
                if (paymentShift.HasValue && await _context.PurchaseInvoices.AsNoTracking()
                    .AnyAsync(item => item.Id == id && item.Status == PurchaseInvoiceStatus.Cancelled, cancellationToken))
                {
                    return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.AlreadyCancelled);
                }
            }

            // Lock order 1 (ADR-0007): Inventory out for non-serial lines.
            foreach (var group in invoice.Lines
                .Where(line => !line.Variant.Product.IsSerialTracked)
                .GroupBy(line => line.Location))
            {
                var stockLines = group
                    .Select(line => new StockLine(line.VariantId, line.Quantity, line.UnitCost))
                    .ToList();

                var moved = await _stock.MoveAsync(
                    new StockMoveRequest(invoice.BranchId, StockMovementType.PurchaseReturnOut, group.Key, stockLines)
                    {
                        SourceType = DocumentType.PurchaseInvoice,
                        SourceId = invoice.Id,
                        Reason = reason,
                    },
                    cancellationToken);

                if (moved.IsFailure)
                {
                    return Result<PurchaseInvoiceDetails>.Failure(moved.Error);
                }
            }

            // Lock order 1 (ADR-0007): Inventory out for serial-tracked units.
            foreach (var group in serialUnits.GroupBy(unit => unit.Location))
            {
                var unitStockLines = group
                    .Select(unit => new StockLine(unit.VariantId, 1, unit.UnitCost) { Unit = unit })
                    .ToList();

                var moved = await _stock.MoveAsync(
                    new StockMoveRequest(invoice.BranchId, StockMovementType.PurchaseReturnOut, group.Key, unitStockLines)
                    {
                        SourceType = DocumentType.PurchaseInvoice,
                        SourceId = invoice.Id,
                        Reason = reason,
                    },
                    cancellationToken);

                if (moved.IsFailure)
                {
                    return Result<PurchaseInvoiceDetails>.Failure(moved.Error);
                }
            }

            foreach (var unit in serialUnits)
            {
                unit.Status = ProductUnitStatus.ReturnedToSupplier;
            }

            // Lock order 2 (ADR-0007): Supplier Balance reversal.
            await _balanceLock.AcquireAsync(invoice.SupplierId, invoice.BranchId, cancellationToken);
            if (await _context.PurchaseInvoices.AsNoTracking().AnyAsync(
                item => item.Id == id && item.Status == PurchaseInvoiceStatus.Cancelled, cancellationToken))
            {
                return Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.AlreadyCancelled);
            }

            var originalInvoiceEntryId = await _context.SupplierEntries
                .IgnoreQueryFilters()
                .Where(entry => entry.SourceType == DocumentType.PurchaseInvoice
                    && entry.SourceId == invoice.Id
                    && entry.Type == SupplierEntryType.PurchaseInvoice)
                .Select(entry => (long?)entry.Id)
                .FirstOrDefaultAsync(cancellationToken);

            await _ledger.PostAsync(
                invoice.SupplierId,
                invoice.BranchId,
                SupplierEntryType.InvoiceCancellation,
                invoice.Total,
                sourceType: DocumentType.PurchaseInvoice,
                sourceId: invoice.Id,
                reversalOfEntryId: originalInvoiceEntryId,
                reason: reason,
                cancellationToken: cancellationToken);

            var now = _clock.UtcNow;

            if (invoice.SupplierPaymentId is { } paymentId)
            {
                var payment = await _context.SupplierPayments
                    .IgnoreQueryFilters()
                    .SingleOrDefaultAsync(item => item.Id == paymentId, cancellationToken);

                if (payment is not null && payment.Status == SupplierPaymentStatus.Posted)
                {
                    var posting = await _paymentShifts.PrepareMoneyAsync(invoice.BranchId, financeActive ? request.ShiftId : null,
                        payment.PaymentMethodKindSnapshot, payment.PaymentMethodId, request.WalletAccountId, payment.Direction,
                        payment.Amount, payment.Id, requestedAtUtc: null, cancellationToken);
                    if (posting.IsFailure)
                    {
                        return Result<PurchaseInvoiceDetails>.Failure(posting.Error);
                    }

                    var originalPaymentEntryId = await _context.SupplierEntries
                        .IgnoreQueryFilters()
                        .Where(entry => entry.SourceType == DocumentType.SupplierPayment
                            && entry.SourceId == payment.Id
                            && entry.Type == SupplierEntryType.Payment)
                        .Select(entry => (long?)entry.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    payment.Status = SupplierPaymentStatus.Voided;
                    payment.VoidedAtUtc = posting.Value.AtUtc;
                    payment.VoidedById = _currentUser.UserId;
                    payment.VoidReason = reason;
                    await _paymentShifts.PostMoneyAsync(posting.Value, payment, SupplierMoneyEvent.Voided, cancellationToken);

                    await _ledger.PostAsync(
                        invoice.SupplierId,
                        invoice.BranchId,
                        SupplierEntryType.PaymentVoid,
                        payment.Amount,
                        sourceType: DocumentType.SupplierPayment,
                        sourceId: payment.Id,
                        reversalOfEntryId: originalPaymentEntryId,
                        reason: reason,
                        cancellationToken: cancellationToken);

                    _activity.Add(new ActivityEntry(
                        ActivityActions.SupplierPaymentVoided,
                        ActivityEntityTypes.SupplierPayment,
                        payment.Id.ToString(CultureInfo.InvariantCulture))
                    {
                        Reason = reason,
                    });
                }
            }

            invoice.Status = PurchaseInvoiceStatus.Cancelled;
            invoice.CancelledAtUtc = now;
            invoice.CancelledById = _currentUser.UserId;
            invoice.CancelReason = reason;

            _activity.Add(new ActivityEntry(
                ActivityActions.PurchaseInvoiceCancelled,
                ActivityEntityTypes.PurchaseInvoice,
                invoice.Id.ToString(CultureInfo.InvariantCulture))
            {
                Reason = reason,
                NewValues = new { invoice.Number, invoice.Total },
            });

            await _context.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<PurchaseInvoiceDetails>.Success(new PurchaseInvoiceDetails(
                invoice.Id,
                invoice.Number,
                invoice.BranchId,
                invoice.Branch.Name,
                invoice.SupplierId,
                invoice.Supplier.Name,
                invoice.SupplierInvoiceNo,
                invoice.InvoiceDateUtc,
                invoice.Total,
                invoice.PaidAtCreation,
                invoice.PaymentMethodId,
                invoice.PaymentMethod?.Name,
                invoice.SupplierPaymentId,
                invoice.Status,
                invoice.CancelledAtUtc,
                invoice.CancelReason,
                invoice.Notes,
                invoice.CreatedAtUtc,
                invoice.Lines
                    .OrderBy(line => line.Id)
                    .Select(line => new PurchaseInvoiceLineDetails(
                        line.Id,
                        line.VariantId,
                        line.Variant.DisplayName,
                        line.Location,
                        line.Quantity,
                        line.UnitCost,
                        line.LineTotal,
                        line.ReturnedQuantity,
                        line.AppliedSalePrice,
                        line.AppliedMinSalePrice,
                        line.Notes))
                    .ToList()));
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
        CreatePurchaseInvoiceLineRequest Request,
        Elmahata.Domain.Catalog.ProductVariant Variant,
        decimal UnitCost,
        decimal LineTotal);
}
