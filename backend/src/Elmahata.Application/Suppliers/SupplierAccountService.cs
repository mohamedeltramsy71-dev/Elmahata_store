using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Suppliers;

/// <summary>Posts owner-only manual adjustments and opening balances on supplier accounts.</summary>
public sealed class SupplierAccountService
{
    private static readonly Error AmountZero =
        Error.Validation("مبلغ التسوية لا يمكن أن يكون صفراً.", ErrorCodes.SupplierAdjustmentAmountZero);

    private static readonly Error ReasonRequired =
        Error.Validation("سبب التسوية مطلوب.", ErrorCodes.ReasonRequired);

    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly SupplierLedgerWriter _ledger;
    private readonly IActivityLogger _activity;

    public SupplierAccountService(
        IAppDbContext context,
        StockBranchResolver branches,
        SupplierLedgerWriter ledger,
        IActivityLogger activity)
    {
        _context = context;
        _branches = branches;
        _ledger = ledger;
        _activity = activity;
    }

    public async Task<Result<SupplierEntryItem>> AdjustAsync(
        int supplierId,
        SupplierAccountAdjustmentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        if (reason is null)
        {
            return Result<SupplierEntryItem>.Failure(ReasonRequired);
        }

        var amount = Money.Round2(request.Amount);
        if (amount == 0m)
        {
            return Result<SupplierEntryItem>.Failure(AmountZero);
        }

        var branchResult = await _branches.ResolveAsync(request.BranchId, cancellationToken);
        if (branchResult.IsFailure)
        {
            return Result<SupplierEntryItem>.Failure(branchResult.Error);
        }

        var branchId = branchResult.Value;

        if (!await _context.Suppliers.AnyAsync(item => item.Id == supplierId, cancellationToken))
        {
            return Result<SupplierEntryItem>.Failure(SupplierErrors.NotFound);
        }

        var entryType = request.IsOpeningBalance
            ? SupplierEntryType.OpeningBalance
            : SupplierEntryType.Adjustment;

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var entry = await _ledger.PostAsync(
                supplierId,
                branchId,
                entryType,
                amount,
                reason: reason,
                cancellationToken: cancellationToken);

            _activity.Add(new ActivityEntry(
                ActivityActions.SupplierAccountAdjusted,
                ActivityEntityTypes.Supplier,
                supplierId.ToString(CultureInfo.InvariantCulture))
            {
                Reason = reason,
                NewValues = new
                {
                    BranchId = branchId,
                    Type = entryType,
                    Amount = entry.Amount,
                    entry.BalanceAfter,
                },
            });

            await _context.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Result<SupplierEntryItem>.Success(new SupplierEntryItem(
                entry.Id,
                entry.BranchId,
                entry.Type,
                entry.Amount,
                entry.BalanceAfter,
                entry.SourceType,
                entry.SourceId,
                entry.ReversalOfEntryId,
                entry.Reason,
                entry.CreatedAtUtc,
                entry.CreatedById));
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }
}