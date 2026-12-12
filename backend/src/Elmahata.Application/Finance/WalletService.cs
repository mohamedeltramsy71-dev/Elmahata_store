using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class WalletService(IAppDbContext db, StockBranchResolver branches, IFinanceRowLocks locks,
    ICurrentUser actor, IActivityLogger activity, ISaveConflictDetector conflicts)
{
    private static readonly Error Missing = Error.NotFound("المحفظة غير موجودة.", "finance_wallet_not_found");
    private static readonly Error Duplicate = Error.Conflict("مفتاح المحفظة مستخدم في هذا الفرع.", "finance_wallet_key_taken");
    private static readonly Error InvalidMethod = Error.Conflict("اختر وسيلة دفع من نوع محفظة نشطة.", "finance_wallet_method_unavailable");

    public async Task<Result<IReadOnlyList<WalletDetails>>> ListAsync(int? branchId, bool includeInactive, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<IReadOnlyList<WalletDetails>>.Failure(branch.Error);
        }

        var wallets = await (from account in db.MoneyAccounts.AsNoTracking()
                             join method in db.PaymentMethods.AsNoTracking() on account.PaymentMethodId equals (int?)method.Id
                             where account.BranchId == branch.Value && account.Kind == AccountKind.Wallet
                                && (includeInactive || account.IsActive)
                             orderby account.Name, account.Id
                             select new WalletDetails(account.Id, account.BranchId, method.Id, method.Name,
                                 account.WalletKey!, account.Name, account.Balance, account.IsActive)).ToListAsync(token);
        return Result<IReadOnlyList<WalletDetails>>.Success(wallets);
    }

    public async Task<Result<WalletDetails>> CreateAsync(CreateWalletRequest request, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(request.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<WalletDetails>.Failure(branch.Error);
        }

        string key = request.WalletKey.Trim();
        string name = request.Name.Trim();
        if (key.Length is 0 or > 100 || name.Length is 0 or > 160)
        {
            return Result<WalletDetails>.Failure(Error.Validation("اسم المحفظة ومفتاحها مطلوبان."));
        }

        int branchId = branch.Value;
        if (!await CanUseBranchAsync(branchId, token))
        {
            return Result<WalletDetails>.Failure(Error.Conflict("الحسابات المالية غير مفعّلة في هذا الفرع.",
                "finance_branch_unavailable"));
        }

        // The idempotency filter owns this transaction, including the activity and the response.
        await locks.WalletMethodAsync(request.PaymentMethodId, token);
        var method = await ReadMethodAsync(request.PaymentMethodId, token);
        if (method is not { Kind: PaymentMethodKind.Wallet, IsActive: true })
        {
            return Result<WalletDetails>.Failure(InvalidMethod);
        }

        if (await db.MoneyAccounts.AnyAsync(a => a.BranchId == branchId && a.WalletKey == key, token))
        {
            return Result<WalletDetails>.Failure(Duplicate);
        }

        var account = new MoneyAccount
        {
            BranchId = branchId, Kind = AccountKind.Wallet, Name = name, WalletKey = key, PaymentMethodId = method.Id,
        };
        db.MoneyAccounts.Add(account);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException e) when (conflicts.Detect(e) == SaveConflict.DuplicateValue)
        {
            return Result<WalletDetails>.Failure(Duplicate);
        }

        Record(ActivityActions.WalletCreated, account, null);
        await db.SaveChangesAsync(token);
        return Result<WalletDetails>.Success(Details(account, method));
    }

    public async Task<Result<WalletDetails>> UpdateAsync(long id, UpdateWalletRequest request, CancellationToken token)
    {
        string name = request.Name.Trim();
        if (name.Length is 0 or > 160)
        {
            return Result<WalletDetails>.Failure(Error.Validation("اسم المحفظة مطلوب."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var methodId = await db.MoneyAccounts.AsNoTracking().Where(a => a.Id == id && a.Kind == AccountKind.Wallet)
            .Select(a => a.PaymentMethodId).SingleOrDefaultAsync(token);
        if (methodId is not int walletMethodId)
        {
            return Result<WalletDetails>.Failure(Missing);
        }

        await locks.WalletMethodAsync(walletMethodId, token);
        var account = await db.MoneyAccounts.SingleOrDefaultAsync(a => a.Id == id && a.Kind == AccountKind.Wallet, token);
        if (account is null)
        {
            return Result<WalletDetails>.Failure(Missing);
        }

        bool active = request.IsActive ?? account.IsActive;
        if (!active && account.Balance != 0m)
        {
            return Result<WalletDetails>.Failure(Error.Conflict("صفّر رصيد المحفظة قبل إيقافها.", "finance_wallet_has_balance"));
        }

        var method = await ReadMethodAsync(walletMethodId, token)
            ?? throw new InvalidOperationException("The wallet payment method is missing.");
        if (active && (!method.IsActive || method.Kind != PaymentMethodKind.Wallet))
        {
            return Result<WalletDetails>.Failure(InvalidMethod);
        }

        if (active && !account.IsActive && !await CanUseBranchAsync(account.BranchId, token))
        {
            return Result<WalletDetails>.Failure(Error.Conflict("الحسابات المالية غير مفعّلة في هذا الفرع.",
                "finance_branch_unavailable"));
        }

        if (account.Name != name || account.IsActive != active)
        {
            var before = new { account.Name, account.IsActive };
            account.Name = name;
            account.IsActive = active;
            Record(ActivityActions.WalletUpdated, account, before);
            try
            {
                await db.SaveChangesAsync(token);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<WalletDetails>.Failure(Error.Conflict("تغيّرت المحفظة. أعد تحميلها وحاول مجددًا.",
                    "finance_wallet_changed"));
            }
        }

        await transaction.CommitAsync(token);
        return Result<WalletDetails>.Success(Details(account, method));
    }

    private Task<PaymentMethod?> ReadMethodAsync(int id, CancellationToken token) =>
        db.PaymentMethods.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, token);

    private Task<bool> CanUseBranchAsync(int branchId, CancellationToken token) =>
        db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive
            && db.FinanceActivations.Any(a => a.BranchId == b.Id), token);

    private static WalletDetails Details(MoneyAccount account, PaymentMethod method) =>
        new(account.Id, account.BranchId, method.Id, method.Name, account.WalletKey!, account.Name, account.Balance, account.IsActive);

    private void Record(string action, MoneyAccount account, object? before) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.MoneyAccount, account.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor.UserId, account.BranchId),
            OldValues = before,
            NewValues = new { account.Name, account.IsActive, account.PaymentMethodId },
        });
}
