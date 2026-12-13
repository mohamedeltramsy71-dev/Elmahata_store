using Elmahata.Application.Abstractions;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

internal static class PayrollPaymentHistory
{
    internal static IQueryable<PayrollPaymentDetails> Query(IAppDbContext db, IQueryable<PayrollPayment> payments) =>
        from payment in payments.AsNoTracking()
        join transaction in db.MoneyTransactions.AsNoTracking()
            on new { payment.BranchId, TransactionId = payment.MoneyTransactionId }
            equals new { transaction.BranchId, TransactionId = transaction.Id }
        let reversalId = db.MoneyTransactions.Where(t => t.BranchId == payment.BranchId && t.ReversalOfId == transaction.Id)
            .Select(t => (long?)t.Id).FirstOrDefault()
        orderby payment.PaidAtUtc, payment.Id
        select new PayrollPaymentDetails(payment.Id, payment.PayrollRunId, transaction.Id, transaction.Number,
            payment.Amount, payment.PaidAtUtc, payment.PaidById, reversalId);

    internal static decimal PaidAmount(IEnumerable<PayrollPaymentDetails> payments) =>
        payments.Where(p => !p.ReversalTransactionId.HasValue).Sum(p => p.Amount);
}
