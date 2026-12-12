using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Stock;
using Elmahata.Application.Suppliers;
using Elmahata.Domain.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>
/// Posts and voids supplier payments following ADR-0007 lock ordering:
/// Supplier Balance -> Document Numbering.
/// </summary>
public sealed class SupplierPaymentService
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly SupplierLedgerWriter _ledger;
    private readonly SupplierPaymentShiftLock _paymentShifts;
    private readonly ISupplierBalanceLock _balanceLock;
    private readonly IDocumentNumberService _numbers;
    private readonly IActivityLogger _activity;
    private readonly ICurrentUser _currentUser;

    public SupplierPaymentService(
        IAppDbContext context,
        StockBranchResolver branches,
        SupplierLedgerWriter ledger,
        SupplierPaymentShiftLock paymentShifts,
        ISupplierBalanceLock balanceLock,
        IDocumentNumberService numbers,
        IActivityLogger activity,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _ledger = ledger;
        _paymentShifts = paymentShifts;
        _balanceLock = balanceLock;
        _numbers = numbers;
        _activity = activity;
        _currentUser = currentUser;
    }

    public async Task<Result<SupplierPaymentDetails>> CreateAsync(
        CreateSupplierPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var amount = Money.Round2(request.Amount);
        if (amount <= 0m)
        {
            return Result<SupplierPaymentDetails>.Failure(SupplierPaymentErrors.InvalidAmount);
        }

        var branchResult = await _branches.ResolveAsync(request.BranchId, cancellationToken);
        if (branchResult.IsFailure)
        {
            return Result<SupplierPaymentDetails>.Failure(branchResult.Error);
        }

        var branchId = branchResult.Value;

        var supplier = await _context.Suppliers
            .AsNoTracking()
            .Where(item => item.Id == request.SupplierId)
            .Select(item => new { item.Id, item.Name, item.IsActive })
            .SingleOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return Result<SupplierPaymentDetails>.Failure(PurchaseInvoiceErrors.SupplierNotFound);
        }

        if (!supplier.IsActive)
        {
            return Result<SupplierPaymentDetails>.Failure(PurchaseInvoiceErrors.SupplierInactive);
        }

        var method = await _context.PaymentMethods
            .AsNoTracking()
            .Where(item => item.Id == request.PaymentMethodId)
            .Select(item => new { item.Id, item.Name, item.IsActive, item.Kind })
            .SingleOrDefaultAsync(cancellationToken);

        if (method is null)
        {
            return Result<SupplierPaymentDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodNotFound);
        }

        if (!method.IsActive)
        {
            return Result<SupplierPaymentDetails>.Failure(PurchaseInvoiceErrors.PaymentMethodInactive);
        }

        var branchName = await _context.Branches
            .AsNoTracking()
            .Where(branch => branch.Id == branchId)
            .Select(branch => branch.Name)
            .SingleAsync(cancellationToken);

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            if (await _paymentShifts.CheckOpenAsync(branchId, request.ShiftId, cancellationToken) is { } shiftError)
            {
                return Result<SupplierPaymentDetails>.Failure(shiftError);
            }

            await _balanceLock.AcquireAsync(supplier.Id, branchId, cancellationToken);
            var posting = await _paymentShifts.PrepareMoneyAsync(branchId, request.ShiftId, method.Kind, method.Id,
                request.WalletAccountId, request.Direction, amount, voidPaymentId: null, request.PaidAtUtc, cancellationToken);
            if (posting.IsFailure)
            {
                return Result<SupplierPaymentDetails>.Failure(posting.Error);
            }

            var payment = new SupplierPayment
            {
                Number = $"TMP-{Guid.NewGuid():N}"[..20],
                BranchId = branchId,
                SupplierId = supplier.Id,
                Direction = request.Direction,
                PaymentMethodId = method.Id,
                PaymentMethodKindSnapshot = method.Kind,
                Amount = amount,
                PaidAtUtc = posting.Value.AtUtc,
                ShiftId = request.ShiftId,
                Reference = NormalizeOptional(request.Reference),
                Notes = NormalizeOptional(request.Notes),
                Status = SupplierPaymentStatus.Posted,
            };

            _context.SupplierPayments.Add(payment);
            await _context.SaveChangesAsync(cancellationToken);

            // Lock order 2 (ADR-0007): Supplier Balance.
            var entryType = request.Direction == SupplierPaymentDirection.ToSupplier
                ? SupplierEntryType.Payment
                : SupplierEntryType.Refund;

            await _ledger.PostAsync(
                supplier.Id,
                branchId,
                entryType,
                amount,
                sourceType: DocumentType.SupplierPayment,
                sourceId: payment.Id,
                reason: payment.Notes,
                cancellationToken: cancellationToken);

            // Lock order 3 (ADR-0007): Document Numbering (last so failures leave no gaps).
            var number = await _numbers.NextAsync(branchId, DocumentType.SupplierPayment, cancellationToken);
            payment.Number = number.Text;
            await _paymentShifts.PostMoneyAsync(posting.Value, payment, SupplierMoneyEvent.Posted, cancellationToken);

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
                    payment.Direction,
                    payment.PaymentMethodId,
                    payment.Amount,
                },
            });

            await _context.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<SupplierPaymentDetails>.Success(new SupplierPaymentDetails(
                payment.Id,
                payment.Number,
                payment.BranchId,
                branchName,
                payment.SupplierId,
                supplier.Name,
                payment.Direction,
                payment.PaymentMethodId,
                method.Name,
                payment.Amount,
                payment.PaidAtUtc,
                payment.ShiftId,
                payment.PurchaseInvoiceId,
                payment.PurchaseReturnId,
                payment.Reference,
                payment.Notes,
                payment.Status,
                payment.VoidedAtUtc,
                payment.VoidReason,
                payment.CreatedAtUtc));
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<Result<SupplierPaymentDetails>> VoidAsync(
        long id,
        VoidSupplierPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var reason = NormalizeOptional(request.Reason);
        if (reason is null)
        {
            return Result<SupplierPaymentDetails>.Failure(SupplierPaymentErrors.VoidReasonRequired);
        }

        var source = await _context.SupplierPayments.AsNoTracking().Where(item => item.Id == id)
            .Select(item => new { item.ShiftId, item.SupplierId, item.BranchId }).SingleOrDefaultAsync(cancellationToken);
        if (source is null)
        {
            return Result<SupplierPaymentDetails>.Failure(SupplierPaymentErrors.NotFound);
        }

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            bool financeActive = await _paymentShifts.IsFinanceActiveAsync(source.BranchId, cancellationToken);
            if (financeActive)
            {
                if (await _paymentShifts.CheckOpenAsync(source.BranchId, request.ShiftId, cancellationToken) is { } shiftError)
                {
                    return Result<SupplierPaymentDetails>.Failure(shiftError);
                }
            }
            else
            {
                await _paymentShifts.LockForReversalAsync(source.ShiftId, cancellationToken);
            }

            await _balanceLock.AcquireAsync(source.SupplierId, source.BranchId, cancellationToken);

            var payment = await _context.SupplierPayments
                .Include(item => item.Branch)
                .Include(item => item.Supplier)
                .Include(item => item.PaymentMethod)
                .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

            if (payment is null)
            {
                return Result<SupplierPaymentDetails>.Failure(SupplierPaymentErrors.NotFound);
            }

            if (payment.Status == SupplierPaymentStatus.Voided)
            {
                return Result<SupplierPaymentDetails>.Failure(SupplierPaymentErrors.AlreadyVoided);
            }

            var posting = await _paymentShifts.PrepareMoneyAsync(payment.BranchId, financeActive ? request.ShiftId : null,
                payment.PaymentMethodKindSnapshot, payment.PaymentMethodId, request.WalletAccountId, payment.Direction,
                payment.Amount, payment.Id, requestedAtUtc: null, cancellationToken);
            if (posting.IsFailure)
            {
                return Result<SupplierPaymentDetails>.Failure(posting.Error);
            }

            var originalType = payment.Direction == SupplierPaymentDirection.ToSupplier
                ? SupplierEntryType.Payment
                : SupplierEntryType.Refund;

            var originalEntryId = await _context.SupplierEntries
                .IgnoreQueryFilters()
                .Where(entry => entry.SourceType == DocumentType.SupplierPayment
                    && entry.SourceId == payment.Id
                    && entry.Type == originalType)
                .Select(entry => (long?)entry.Id)
                .FirstOrDefaultAsync(cancellationToken);

            // Reversing ToSupplier (-Amount) posts +Amount via PaymentVoid;
            // reversing FromSupplier (+Amount) posts -Amount via Adjustment.
            if (payment.Direction == SupplierPaymentDirection.ToSupplier)
            {
                await _ledger.PostAsync(
                    payment.SupplierId,
                    payment.BranchId,
                    SupplierEntryType.PaymentVoid,
                    payment.Amount,
                    sourceType: DocumentType.SupplierPayment,
                    sourceId: payment.Id,
                    reversalOfEntryId: originalEntryId,
                    reason: reason,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await _ledger.PostAsync(
                    payment.SupplierId,
                    payment.BranchId,
                    SupplierEntryType.Adjustment,
                    -payment.Amount,
                    sourceType: DocumentType.SupplierPayment,
                    sourceId: payment.Id,
                    reversalOfEntryId: originalEntryId,
                    reason: reason,
                    cancellationToken: cancellationToken);
            }

            payment.Status = SupplierPaymentStatus.Voided;
            payment.VoidedAtUtc = posting.Value.AtUtc;
            payment.VoidedById = _currentUser.UserId;
            payment.VoidReason = reason;
            await _paymentShifts.PostMoneyAsync(posting.Value, payment, SupplierMoneyEvent.Voided, cancellationToken);

            _activity.Add(new ActivityEntry(
                ActivityActions.SupplierPaymentVoided,
                ActivityEntityTypes.SupplierPayment,
                payment.Id.ToString(CultureInfo.InvariantCulture))
            {
                Reason = reason,
                NewValues = new { payment.Number, payment.Direction, payment.Amount },
            });

            await _context.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<SupplierPaymentDetails>.Success(new SupplierPaymentDetails(
                payment.Id,
                payment.Number,
                payment.BranchId,
                payment.Branch.Name,
                payment.SupplierId,
                payment.Supplier.Name,
                payment.Direction,
                payment.PaymentMethodId,
                payment.PaymentMethod.Name,
                payment.Amount,
                payment.PaidAtUtc,
                payment.ShiftId,
                payment.PurchaseInvoiceId,
                payment.PurchaseReturnId,
                payment.Reference,
                payment.Notes,
                payment.Status,
                payment.VoidedAtUtc,
                payment.VoidReason,
                payment.CreatedAtUtc));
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
}