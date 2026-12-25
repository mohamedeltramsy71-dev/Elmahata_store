using System.ComponentModel.DataAnnotations;
using System.Text;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class PayWebRefundRequest
{
    public Guid PaymentKey { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal Amount { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long AccountId { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reference { get; init; } = string.Empty;
}

public sealed record WebRefundPaymentDetails(long Id, long DueId, Guid PaymentKey, decimal Amount,
    long AccountId, long? ShiftId, long MoneyTransactionId, DateTime PostedAtUtc, string Reference);

public sealed class WebRefundPosting(IAppDbContext db, ICurrentUser staff, WebBranchScope scope, IShiftRowLock shifts,
    IFinanceRowLocks locks, MoneyPostingService money, WebOrderPayments payments, ISaveConflictDetector conflicts)
{
    private static readonly Error KeyReused = Error.Conflict("مفتاح الصرف مستخدم ببيانات مختلفة.", "web_refund_key_reused");

    public async Task<IReadOnlyList<WebRefundPaymentDetails>> HistoryAsync(int branch, long dueId, long? afterId, CancellationToken token)
    {
        var rows = await db.WebRefundPayments.AsNoTracking().Where(row => row.BranchId == branch && row.DueId == dueId &&
            row.Id > (afterId ?? 0)).OrderBy(row => row.Id).Take(100).ToArrayAsync(token);
        return rows.Select(Details).ToArray();
    }

    public async Task<Result<WebRefundPaymentDetails>> PayAsync(int branch, long dueId, PayWebRefundRequest request, CancellationToken token)
    {
        if (scope.BranchId != branch || staff.UserId is not int actor || db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Refund posting requires a staff branch and transaction.");

        string reference = request.Reference.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        if (dueId <= 0 || request.PaymentKey == Guid.Empty || request.Amount <= 0m || !new CashAmountAttribute().IsValid(request.Amount) ||
            request.AccountId <= 0 || request.ShiftId is <= 0 || reference.Length is 0 or > 100)
            return Result<WebRefundPaymentDetails>.Failure(Error.Validation("بيانات صرف المرتجع غير صالحة.", "web_refund_invalid"));

        var orderNumber = await (from due in db.WebRefundDues.AsNoTracking()
                                 join order in db.WebOrders.AsNoTracking() on due.OrderId equals order.Id
                                 where due.Id == dueId && due.BranchId == branch && order.BranchId == branch
                                 select order.Number).SingleOrDefaultAsync(token);
        if (orderNumber is null)
            return Result<WebRefundPaymentDetails>.Failure(Error.NotFound("استحقاق الرد غير موجود.", "web_refund_not_found"));

        // The money writer will revalidate the shift and drawer. Take the shift lock first.
        if (request.ShiftId is long shift) await shifts.AcquireAsync(shift, token);
        await locks.WebRefundDueAsync(branch, dueId, token);

        var prior = await db.WebRefundPayments.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(row => row.PaymentKey == request.PaymentKey, token);
        if (prior is not null)
            return prior.BranchId == branch && prior.DueId == dueId && prior.AccountId == request.AccountId &&
                prior.ShiftId == request.ShiftId && prior.Amount == request.Amount && prior.Reference == reference
                ? Result<WebRefundPaymentDetails>.Success(Details(prior))
                : Result<WebRefundPaymentDetails>.Failure(KeyReused);

        var remaining = await payments.RemainingAsync(branch, dueId, token);
        if (request.Amount > remaining)
            return Result<WebRefundPaymentDetails>.Failure(Error.Conflict("مبلغ الصرف أكبر من الاستحقاق المتبقي.", "web_refund_exceeds_remaining"));

        var posted = await money.PostWebRefundAsync(branch, new(request.AccountId, request.ShiftId), request.Amount,
            reference, orderNumber, token);
        if (posted.IsFailure) return Result<WebRefundPaymentDetails>.Failure(posted.Error);

        var payment = new WebRefundPayment
        {
            BranchId = branch, DueId = dueId, PaymentKey = request.PaymentKey, Amount = request.Amount,
            AccountId = request.AccountId, ShiftId = request.ShiftId, MoneyTransactionId = posted.Value.Id,
            PostedAtUtc = posted.Value.OccurredAtUtc, ActorId = actor, Reference = reference,
        };
        db.WebRefundPayments.Add(payment);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException error) when (conflicts.Detect(error) == SaveConflict.DuplicateValue)
        {
            return Result<WebRefundPaymentDetails>.Failure(KeyReused);
        }
        return Result<WebRefundPaymentDetails>.Success(Details(payment));
    }

    internal static WebRefundPaymentDetails Details(WebRefundPayment row) =>
        new(row.Id, row.DueId, row.PaymentKey, row.Amount, row.AccountId, row.ShiftId, row.MoneyTransactionId, row.PostedAtUtc, row.Reference);
}
