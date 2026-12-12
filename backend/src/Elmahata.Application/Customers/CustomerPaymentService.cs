using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Application.Sales;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Customers;

/// <summary>Posts standalone account payments and reversals inside the idempotency transaction.</summary>
public sealed class CustomerPaymentService
{
    private static readonly Error NotFound = Error.NotFound("سند العميل غير موجود.");
    private static readonly Error AlreadyReversed = Error.Conflict("السند اتعمله عكس بالفعل.", "customer_payment_reversed");

    private readonly IAppDbContext _context;
    private readonly SaleShiftResolver _shifts;
    private readonly CustomerLedgerWriter _ledger;
    private readonly IDocumentNumberService _numbers;
    private readonly ICurrentUser _user;
    private readonly PaymentMoneyPosting _money;
    private readonly IActivityLogger _activity;

    public CustomerPaymentService(
        IAppDbContext context, SaleShiftResolver shifts, CustomerLedgerWriter ledger,
        IDocumentNumberService numbers, ICurrentUser user, PaymentMoneyPosting money, IActivityLogger activity)
    {
        _context = context;
        _shifts = shifts;
        _ledger = ledger;
        _numbers = numbers;
        _user = user;
        _money = money;
        _activity = activity;
    }

    private int Cashier => _user.UserId ?? throw new InvalidOperationException("A cashier must be signed in.");

    public Task<Result<CustomerPaymentDetails>> CollectAsync(CreateCustomerPaymentRequest request, CancellationToken cancellationToken) =>
        PostAsync(request, CustomerPaymentPurpose.AccountCollection, cancellationToken);

    public Task<Result<CustomerPaymentDetails>> RefundAsync(CreateCustomerPaymentRequest request, CancellationToken cancellationToken) =>
        PostAsync(request, CustomerPaymentPurpose.CreditRefund, cancellationToken);

    private async Task<Result<CustomerPaymentDetails>> PostAsync(
        CreateCustomerPaymentRequest request, CustomerPaymentPurpose purpose, CancellationToken cancellationToken)
    {
        bool refund = purpose == CustomerPaymentPurpose.CreditRefund;
        string? reason = Clean(request.Reason);
        string? reference = Clean(request.WalletReference);
        if (request.Amount <= 0m || !new CashAmountAttribute().IsValid(request.Amount) || (refund && reason is null))
        {
            return Fail(Error.Validation("أدخل مبلغًا موجبًا واكتب سبب رد الرصيد عند الصرف."));
        }

        var shift = await _shifts.AcquireAsync(Cashier, request.MachineKey, cancellationToken);
        if (shift.IsFailure)
        {
            return Fail(shift.Error);
        }

        if (!await _context.Customers.AnyAsync(item => item.Id == request.CustomerId && item.IsActive, cancellationToken))
        {
            return Fail(Error.NotFound("العميل النشط غير موجود."));
        }

        var method = await _context.PaymentMethods.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.PaymentMethodId && item.IsActive, cancellationToken);
        if (method is null)
        {
            return Fail(Error.NotFound("وسيلة الدفع النشطة غير موجودة."));
        }

        if (reference is not null && method.Kind != PaymentMethodKind.Wallet)
        {
            return Fail(Error.Validation("مرجع التحويل يُستخدم مع المحفظة."));
        }

        var balance = await _ledger.LockBalanceAsync(request.CustomerId, shift.Value.BranchId, cancellationToken);
        decimal available = refund
            ? CustomerLedgerRules.MaximumCreditRefund(balance?.Balance ?? 0m)
            : CustomerLedgerRules.MaximumCollection(balance?.Balance ?? 0m);
        if (balance is null || request.Amount > available)
        {
            return Fail(refund
                ? Error.Conflict("المبلغ أكبر من الرصيد الدائن المتاح للرد.", "customer_refund_exceeds_credit")
                : Error.Conflict("المبلغ أكبر من مديونية العميل.", "customer_payment_exceeds_debt"));
        }

        var direction = refund ? CustomerPaymentDirection.Refund : CustomerPaymentDirection.Receipt;
        var posting = await _money.PrepareAsync(shift.Value, method.Kind, method.Id, request.WalletAccountId,
            direction, request.Amount, originalPaymentId: null, cancellationToken);
        if (posting.IsFailure)
        {
            return Fail(posting.Error);
        }

        var payment = await NewPaymentAsync(shift.Value, balance.CustomerId, purpose, direction,
            method.Id, method.Name, method.Kind, request.Amount, reference, reason, original: null,
            posting.Value.AtUtc, cancellationToken);
        return await SaveAsync(balance, payment, original: null, posting.Value, cancellationToken);
    }

    public async Task<Result<CustomerPaymentDetails>> VoidAsync(
        long id, VoidCustomerPaymentRequest request, CancellationToken cancellationToken)
    {
        string? reason = Clean(request.Reason);
        string? reference = Clean(request.WalletReference);
        if (reason is null)
        {
            return Fail(Error.Validation("اكتب سبب عكس السند."));
        }

        var shift = await _shifts.AcquireAsync(Cashier, request.MachineKey, cancellationToken);
        if (shift.IsFailure)
        {
            return Fail(shift.Error);
        }

        var source = await _context.CustomerPayments.AsNoTracking().SingleOrDefaultAsync(
            payment => payment.Id == id && payment.BranchId == shift.Value.BranchId, cancellationToken);
        if (source is null)
        {
            return Fail(NotFound);
        }

        if (source.CustomerId is not int customerId
            || source.Purpose is not (CustomerPaymentPurpose.AccountCollection or CustomerPaymentPurpose.CreditRefund))
        {
            return Fail(Error.Conflict("عكس السند المرتبط بفاتورة أو مرتجع يتم من المستند الأصلي.", "customer_payment_direct_void_forbidden"));
        }

        if (reference is not null && source.PaymentMethodKindSnapshot != PaymentMethodKind.Wallet)
        {
            return Fail(Error.Validation("مرجع التحويل يُستخدم مع المحفظة."));
        }

        var balance = await _ledger.LockBalanceAsync(customerId, source.BranchId, cancellationToken);
        if (await _context.CustomerPayments.AnyAsync(item => item.ReversalOfPaymentId == source.Id, cancellationToken))
        {
            return Fail(AlreadyReversed);
        }

        var originalEntry = await _context.CustomerEntries.AsNoTracking().SingleOrDefaultAsync(
            entry => entry.PaymentId == source.Id && entry.CustomerId == customerId
                && entry.BranchId == source.BranchId, cancellationToken);
        if (originalEntry is null || balance is null)
        {
            return Fail(Error.Conflict("السند يحتاج إلى مراجعة دفتر العميل قبل عكسه.", "customer_payment_missing_entry"));
        }

        try
        {
            _ = CustomerLedgerRules.NextBalance(balance.Balance, CustomerLedgerRules.Reverse(originalEntry.SignedAmount));
        }
        catch (ArgumentOutOfRangeException)
        {
            return Fail(Error.Conflict("الرصيد بعد العكس يتجاوز الحد المسموح."));
        }

        var direction = source.Direction == CustomerPaymentDirection.Receipt
            ? CustomerPaymentDirection.Refund
            : CustomerPaymentDirection.Receipt;
        var posting = await _money.PrepareAsync(shift.Value, source.PaymentMethodKindSnapshot, source.PaymentMethodId,
            request.WalletAccountId, direction, source.Amount, source.Id, cancellationToken);
        if (posting.IsFailure)
        {
            return Fail(posting.Error);
        }

        var payment = await NewPaymentAsync(shift.Value, customerId, CustomerPaymentPurpose.Reversal,
            direction, source.PaymentMethodId, source.PaymentMethodNameSnapshot, source.PaymentMethodKindSnapshot,
            source.Amount, reference, reason, source.Id, posting.Value.AtUtc, cancellationToken);
        return await SaveAsync(balance, payment, originalEntry, posting.Value, cancellationToken);
    }

    public async Task<Result<CustomerPaymentDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var payment = await _context.CustomerPayments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (payment is null)
        {
            return Fail(NotFound);
        }

        decimal? balance = await _context.CustomerEntries.AsNoTracking().Where(item => item.PaymentId == id)
            .Select(item => (decimal?)item.BalanceAfter).SingleOrDefaultAsync(cancellationToken);
        long? reversedBy = await _context.CustomerPayments.AsNoTracking().Where(item => item.ReversalOfPaymentId == id)
            .Select(item => (long?)item.Id).SingleOrDefaultAsync(cancellationToken);

        return Result<CustomerPaymentDetails>.Success(ToDetails(payment, balance, reversedBy));
    }

    private async Task<CustomerPayment> NewPaymentAsync(
        Shift shift, int customerId, CustomerPaymentPurpose purpose, CustomerPaymentDirection direction,
        int methodId, string methodName, PaymentMethodKind methodKind, decimal amount,
        string? reference, string? reason, long? original, DateTime postedAtUtc, CancellationToken cancellationToken)
    {
        var number = await _numbers.NextAsync(shift.BranchId, DocumentType.CustomerPayment, cancellationToken);
        return new CustomerPayment
        {
            Number = number.Text,
            BranchId = shift.BranchId,
            ShiftId = shift.Id,
            CustomerId = customerId,
            Purpose = purpose,
            Direction = direction,
            PaymentMethodId = methodId,
            PaymentMethodNameSnapshot = methodName,
            PaymentMethodKindSnapshot = methodKind,
            Amount = amount,
            WalletReference = reference,
            Reason = reason,
            ReversalOfPaymentId = original,
            PostedAtUtc = postedAtUtc,
            PostedById = Cashier,
        };
    }

    private async Task<Result<CustomerPaymentDetails>> SaveAsync(
        CustomerBranchBalance balance, CustomerPayment payment, CustomerEntry? original,
        PaymentMoneyPosting.Preparation posting, CancellationToken cancellationToken)
    {
        CustomerPaymentRules.Validate(payment);
        _context.CustomerPayments.Add(payment);
        _ledger.AppendPayment(balance, payment, original);
        await _context.SaveChangesAsync(cancellationToken);
        await _money.PostAsync(posting, payment, cancellationToken);
        _activity.Add(new ActivityEntry(
            original is null ? ActivityActions.CustomerPaymentPosted : ActivityActions.CustomerPaymentReversed,
            ActivityEntityTypes.CustomerPayment, payment.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(payment.PostedById, payment.BranchId),
            Reason = payment.Reason,
            NewValues = new { payment.Number, payment.Amount, payment.Direction, payment.Purpose, payment.ReversalOfPaymentId },
        });
        await _context.SaveChangesAsync(cancellationToken);
        return Result<CustomerPaymentDetails>.Success(ToDetails(payment, balance.Balance, reversedBy: null));
    }

    private static CustomerPaymentDetails ToDetails(CustomerPayment payment, decimal? balance, long? reversedBy) => new(
        payment.Id, payment.Number, payment.CustomerId, payment.BranchId, payment.ShiftId, payment.Purpose,
        payment.Direction, payment.PaymentMethodId, payment.PaymentMethodNameSnapshot, payment.PaymentMethodKindSnapshot,
        payment.Amount, balance, payment.WalletReference, payment.InvoiceId, payment.ReversalOfPaymentId,
        reversedBy, payment.Reason, payment.PostedAtUtc, payment.PostedById);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Result<CustomerPaymentDetails> Fail(Error error) => Result<CustomerPaymentDetails>.Failure(error);
}
