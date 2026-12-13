using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class PayrollPaymentService(IAppDbContext db, MoneyPostingService posting)
{
    private static readonly Error PayrollMissing = Error.NotFound("استحقاق المرتب غير موجود.", "payroll_not_found");
    private static readonly Error InvalidRequest = Error.Validation("راجع مبلغ الدفعة والحساب والوردية والسبب.");

    public async Task<Result<PayrollPaymentReceipt>> PayAsync(long id, PayrollPaymentRequest request, CancellationToken token)
    {
        string reason = request.Reason.Trim();
        if (request.AccountId <= 0 || request.ShiftId is <= 0 || request.Amount is not > 0m
            || !new CashAmountAttribute().IsValid(request.Amount) || reason.Length is 0 or > 300)
        {
            return Result<PayrollPaymentReceipt>.Failure(InvalidRequest);
        }

        var run = await db.PayrollRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, token);
        if (run is null)
        {
            return Result<PayrollPaymentReceipt>.Failure(PayrollMissing);
        }

        var result = await FinancePostingResult.ExecuteAsync(() => posting.PostPayrollPaymentAsync(run,
            new(request.AccountId, request.ShiftId), request.Amount.Value, reason, token));
        if (result.IsFailure)
        {
            return Result<PayrollPaymentReceipt>.Failure(result.Error);
        }

        var header = result.Value;
        var payment = new PayrollPayment
        {
            BranchId = run.BranchId, PayrollRunId = run.Id, MoneyTransactionId = header.Id,
            Amount = request.Amount.Value, PaidAtUtc = header.OccurredAtUtc, PaidById = header.ActorId,
        };
        db.PayrollPayments.Add(payment);
        await db.SaveChangesAsync(token);
        return Result<PayrollPaymentReceipt>.Success(new(payment.Id, header.Id, header.Number));
    }

    public async Task<Result<PayrollPaymentReceipt>> ReverseAsync(long id, long paymentId, ReversePayrollPaymentRequest request,
        CancellationToken token)
    {
        string reason = request.Reason.Trim();
        if (request.ShiftId is <= 0 || reason.Length is 0 or > 300)
        {
            return Result<PayrollPaymentReceipt>.Failure(InvalidRequest);
        }

        var run = await db.PayrollRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, token);
        if (run is null)
        {
            return Result<PayrollPaymentReceipt>.Failure(PayrollMissing);
        }

        var payment = await db.PayrollPayments.AsNoTracking().SingleOrDefaultAsync(p =>
            p.BranchId == run.BranchId && p.PayrollRunId == run.Id && p.Id == paymentId, token);
        if (payment is null)
        {
            return Result<PayrollPaymentReceipt>.Failure(Error.NotFound("دفعة المرتب غير موجودة.", "payroll_payment_not_found"));
        }

        var result = await FinancePostingResult.ExecuteAsync(() => posting.ReversePayrollPaymentAsync(run, payment,
            request.ShiftId, reason, token));
        return result.IsSuccess
            ? Result<PayrollPaymentReceipt>.Success(new(payment.Id, result.Value.Id, result.Value.Number))
            : Result<PayrollPaymentReceipt>.Failure(result.Error);
    }
}
