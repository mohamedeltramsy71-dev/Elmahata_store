using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed record DrawerCount(int TerminalId, decimal Balance);
public sealed record WalletCount(int PaymentMethodId, string Key, string Name, decimal Balance);
public sealed record FinanceOpening(int BranchId, string Reason, IReadOnlyList<DrawerCount> Drawers,
    IReadOnlyList<WalletCount> Wallets);

/// <summary>Initializes counted funds during a branch cutover with legacy posting paused.</summary>
public sealed class FinanceActivationService(IAppDbContext db, IFinanceRowLocks locks, ICurrentUser actor,
    PermissionService permissions, IDocumentNumberService numbers, IClock clock, IActivityLogger activity, StockBranchResolver branches)
{
    private const string AlreadyActive = "Finance is already active for this branch.";
    private const string BranchUnavailable = "Branch unavailable.";
    private const string OpenShifts = "Close every shift before activation.";
    private const string ExistingRecords = "Existing finance records require review before activation.";
    private static readonly Error InvalidCounts = Error.Validation("راجع سبب التفعيل والجرد الفعلي للأدراج والمحافظ.");

    public async Task<Result<FinanceActivationStatus>> StatusAsync(int branchId, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<FinanceActivationStatus>.Failure(branch.Error);
        }

        var activation = await db.FinanceActivations.AsNoTracking().SingleOrDefaultAsync(a => a.BranchId == branchId, token);
        return Result<FinanceActivationStatus>.Success(new(branchId, activation is not null, activation?.StartedAtUtc, activation?.ActivatedById));
    }

    public async Task<Result<FinanceActivationStatus>> ActivateBranchAsync(int branchId, FinanceActivationRequest request,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Drawers is not { } drawers || request.Wallets is not { } wallets
            || drawers.Any(d => d is not { TerminalId: > 0, Balance: not null })
            || wallets.Any(w => w is not { PaymentMethodId: > 0, Balance: not null }
                || string.IsNullOrWhiteSpace(w.Key) || string.IsNullOrWhiteSpace(w.Name)))
        {
            return Result<FinanceActivationStatus>.Failure(InvalidCounts);
        }

        try
        {
            var opening = new FinanceOpening(branchId, request.Reason,
                drawers.Select(d => new DrawerCount(d!.TerminalId, d.Balance!.Value)).ToArray(),
                wallets.Select(w => new WalletCount(w!.PaymentMethodId, w.Key!, w.Name!, w.Balance!.Value)).ToArray());
            var activation = await ActivateAsync(opening, token);
            return Result<FinanceActivationStatus>.Success(new(branchId, true, activation.StartedAtUtc, activation.ActivatedById));
        }
        catch (UnauthorizedAccessException)
        {
            return Result<FinanceActivationStatus>.Failure(Error.Forbidden("تفعيل المالية لهذا الفرع يتطلب صلاحية."));
        }
        catch (ArgumentException)
        {
            return Result<FinanceActivationStatus>.Failure(InvalidCounts);
        }
        catch (InvalidOperationException e) when (e.Message == AlreadyActive)
        {
            return Result<FinanceActivationStatus>.Failure(Error.Conflict("المالية مفعّلة لهذا الفرع بالفعل.", "finance_already_active"));
        }
        catch (InvalidOperationException e) when (e.Message == BranchUnavailable)
        {
            return Result<FinanceActivationStatus>.Failure(Error.NotFound("الفرع غير متاح.", "finance_branch_unavailable"));
        }
        catch (InvalidOperationException e) when (e.Message == OpenShifts)
        {
            return Result<FinanceActivationStatus>.Failure(Error.Conflict("أقفل كل ورديات الفرع قبل التفعيل.", "finance_open_shifts"));
        }
        catch (InvalidOperationException e) when (e.Message == ExistingRecords)
        {
            return Result<FinanceActivationStatus>.Failure(Error.Conflict("راجع السجلات المالية الحالية قبل التفعيل.", "finance_existing_records"));
        }
    }

    public async Task<FinanceActivation> ActivateAsync(FinanceOpening opening, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(opening.BranchId);
        var reason = RequiredText(opening.Reason, 300);
        int branchId = opening.BranchId;

        if (!actor.IsAuthenticated || actor.UserId is not > 0 ||
            (!actor.HasAllBranchAccess && actor.BranchId != branchId))
        {
            throw new UnauthorizedAccessException();
        }

        int userId = actor.UserId.Value;
        var access = await permissions.GetAccessAsync(userId, token);
        if (access is not { IsActive: true, MustChangePassword: false } || !access.Has("Cashbox.Activate"))
        {
            throw new UnauthorizedAccessException();
        }

        // Keep the empty open-shift range stable until the opening figures commit.
        await using var transaction = await db.BeginConsistentReadAsync(token);
        await locks.ActivationAsync(branchId, token);
        if (await db.FinanceActivations.AnyAsync(a => a.BranchId == branchId, token))
        {
            throw new InvalidOperationException(AlreadyActive);
        }

        if (!await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, token))
        {
            throw new InvalidOperationException(BranchUnavailable);
        }

        if (await db.Shifts.AnyAsync(s => s.BranchId == branchId && s.Status == ShiftStatus.Open, token))
        {
            throw new InvalidOperationException(OpenShifts);
        }

        if (await db.MoneyAccounts.AnyAsync(a => a.BranchId == branchId, token)
            || await db.MoneyTransactions.AnyAsync(a => a.BranchId == branchId, token))
        {
            throw new InvalidOperationException(ExistingRecords);
        }

        var accounts = await PrepareAccountsAsync(opening, token);
        var startedAt = clock.UtcNow;
        var activation = new FinanceActivation
        {
            BranchId = branchId, StartedAtUtc = startedAt, ActivatedById = userId, Reason = reason,
        };
        db.FinanceActivations.Add(activation);
        db.MoneyAccounts.AddRange(accounts);
        await db.SaveChangesAsync(token);

        var funded = accounts.Where(a => a.Balance > 0).OrderBy(a => a.Id).ToArray();
        if (funded.Length > 0)
        {
            var number = await numbers.NextAsync(branchId, DocumentType.MoneyTransaction, token);
            var header = new MoneyTransaction
            {
                BranchId = branchId, ActorId = userId, Kind = MoneyTransactionKind.Opening,
                OccurredAtUtc = startedAt, Number = number.Text, Reason = reason,
            };
            db.MoneyTransactions.Add(header);
            await db.SaveChangesAsync(token);

            for (int index = 0; index < funded.Length; index++)
            {
                var account = funded[index];
                db.MoneyEntries.Add(new MoneyEntry
                {
                    BranchId = branchId, TransactionId = header.Id, AccountId = account.Id, LineNo = index + 1,
                    Role = EntryRole.Receipt, SignedAmount = account.Balance, BalanceAfter = account.Balance,
                    CreatedAtUtc = startedAt,
                });
            }
        }

        activity.Add(new ActivityEntry(ActivityActions.FinanceActivated, ActivityEntityTypes.Branch,
            branchId.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(userId, branchId),
            Reason = reason,
            NewValues = new { StartedAtUtc = startedAt, Accounts = accounts.Count, Funded = funded.Length },
        });
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return activation;
    }

    private async Task<List<MoneyAccount>> PrepareAccountsAsync(FinanceOpening opening, CancellationToken token)
    {
        int branchId = opening.BranchId;
        var terminals = await db.Terminals.AsNoTracking().Where(t => t.BranchId == branchId)
            .ToDictionaryAsync(t => t.Id, token);
        var counts = opening.Drawers.Select(d => d.TerminalId).ToHashSet();
        if (counts.Count != opening.Drawers.Count || counts.Any(id => !terminals.ContainsKey(id))
            || terminals.Values.Any(t => t.IsActive && !counts.Contains(t.Id)))
        {
            throw new ArgumentException("Count each active drawer exactly once and use terminals in this branch.");
        }

        var accounts = new List<MoneyAccount>();
        foreach (var drawer in opening.Drawers.OrderBy(d => d.TerminalId))
        {
            var terminal = terminals[drawer.TerminalId];
            var balance = CountedAmount(drawer.Balance);
            if (!terminal.IsActive && balance > 0)
            {
                throw new ArgumentException("Resolve funds in inactive drawers before cutover.");
            }

            accounts.Add(new MoneyAccount
            {
                BranchId = branchId, Name = RequiredText(terminal.Name, 160), Kind = AccountKind.Drawer,
                TerminalId = terminal.Id, Balance = balance, IsActive = terminal.IsActive,
            });
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requestedMethods = opening.Wallets.Select(w => w.PaymentMethodId).Distinct().Order().ToArray();
        foreach (int methodId in requestedMethods)
        {
            await locks.WalletMethodAsync(methodId, token);
        }

        var methods = await db.PaymentMethods.Where(p =>
                requestedMethods.Contains(p.Id) && p.IsActive && p.Kind == PaymentMethodKind.Wallet)
            .Select(p => p.Id).ToListAsync(token);
        foreach (var wallet in opening.Wallets)
        {
            var key = RequiredText(wallet.Key, 100);
            if (!keys.Add(key) || !methods.Contains(wallet.PaymentMethodId))
            {
                throw new ArgumentException("Wallet keys must be unique and use an active wallet method.");
            }

            accounts.Add(new MoneyAccount
            {
                BranchId = branchId, Kind = AccountKind.Wallet, Name = RequiredText(wallet.Name, 160),
                WalletKey = key, PaymentMethodId = wallet.PaymentMethodId, Balance = CountedAmount(wallet.Balance),
            });
        }

        return accounts;
    }

    private static decimal CountedAmount(decimal value)
    {
        if (value < 0 || value > 9_999_999_999_999_999.99m || Money.Round2(value) != value)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return value;
    }

    private static string RequiredText(string value, int length)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        string text = value.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, length);
        return text;
    }
}
