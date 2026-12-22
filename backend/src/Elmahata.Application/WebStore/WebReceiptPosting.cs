using System.ComponentModel.DataAnnotations;
using System.Text;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebProofApproveRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long WalletId { get; init; }

    public decimal Amount { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string TransferReference { get; init; } = string.Empty;
}

public sealed record WebReceiptDetails(long Id, long ProofId, decimal Amount, decimal RefundDue, long MoneyTransactionId);

public sealed class WebReceiptPosting(IAppDbContext db, IClock clock, ICurrentUser staff, WebBranchScope scope,
    MoneyPostingService money, WebOrderPayments payments)
{
    private static readonly Error Mismatch = Error.Conflict("بيانات التحويل الفعلية مختلفة عن الإثبات.", "web_receipt_mismatch");

    public async Task<Result<WebReceiptDetails>> ApproveAsync(int branch, long proofId, WebProofApproveRequest request, CancellationToken token)
    {
        if (staff.UserId is not int actor || scope.BranchId != branch || db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Receipt approval requires an authorized branch and transaction.");

        var orderId = await db.WebPaymentProofs.AsNoTracking().Where(row => row.Id == proofId && row.BranchId == branch)
            .Select(row => (long?)row.OrderId).SingleOrDefaultAsync(token);
        if (orderId is null) return Result<WebReceiptDetails>.Failure(Error.NotFound("الإثبات غير متاح.", "web_proof_not_found"));
        var order = await db.WebOrders.SingleAsync(row => row.Id == orderId && row.BranchId == branch, token);
        db.Entry(order).Property(row => row.Status).IsModified = true;
        await db.SaveChangesAsync(token);

        var proof = await db.WebPaymentProofs.SingleAsync(row => row.Id == proofId && row.BranchId == branch, token);
        var reference = request.TransferReference.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        if (request.Amount <= 0 || Money.Round2(request.Amount) != request.Amount ||
            proof.DestinationWalletId != request.WalletId || proof.DeclaredAmount != request.Amount || proof.NormalizedReference != reference)
            return Result<WebReceiptDetails>.Failure(Mismatch);

        if (proof.Status != WebPaymentProofStatus.Pending)
            return Result<WebReceiptDetails>.Failure(Error.Conflict("الإثبات اتراجع بالفعل.", "web_proof_reviewed"));

        var now = clock.UtcNow;
        var state = await payments.ReadAsync(branch, order.Id, token);
        var live = order.ExpiresAtUtc > now && order.Status is WebOrderStatus.PendingReview or WebOrderStatus.AwaitingApproval;
        var total = await (from attempt in db.WebOrderAttempts.AsNoTracking()
                           join document in db.PriceDocuments.IgnoreQueryFilters().AsNoTracking() on attempt.PriceDocumentId equals document.Id
                           where attempt.BranchId == branch && attempt.OrderId == order.Id && document.BranchId == branch
                           orderby attempt.AttemptNo descending
                           select document.Total).FirstAsync(token);
        var due = !live ? request.Amount : order.Status == WebOrderStatus.AwaitingApproval
            ? 0m : Math.Max(0m, request.Amount - Math.Max(0m, total - state.Applied));

        // Write the proof review with its row version before acquiring the wallet lock.
        proof.Status = WebPaymentProofStatus.Approved;
        proof.ReviewedById = actor;
        proof.ReviewedAtUtc = now;
        db.WebPaymentProofEvents.Add(new WebPaymentProofEvent
        {
            BranchId = branch, ProofId = proof.Id, Status = proof.Status, StaffId = actor, OccurredAtUtc = now,
        });
        var source = new WebOrderEvent
        {
            BranchId = branch, EventKey = $"receipt-{proof.Id}", Kind = "ReceiptVerified",
            FromStatus = order.Status, ToStatus = order.Status, OccurredAtUtc = now,
            ActorKind = WebOrderActorKind.Staff, StaffId = actor,
        };
        order.Events.Add(source);
        await db.SaveChangesAsync(token);

        var posted = await money.PostWebReceiptAsync(branch, proof.DestinationWalletId, request.Amount, reference, order.Number, token);
        if (posted.IsFailure) return Result<WebReceiptDetails>.Failure(posted.Error);

        var receipt = new WebReceipt
        {
            BranchId = branch, OrderId = order.Id, ProofId = proof.Id, WalletAccountId = proof.DestinationWalletId,
            NormalizedReference = reference, Amount = request.Amount, MoneyTransactionId = posted.Value.Id,
            VerifiedById = actor, PostedAtUtc = posted.Value.OccurredAtUtc,
        };
        db.WebReceipts.Add(receipt);
        payments.AddDue(order, source, due, live ? WebRefundDueReason.ExcessReceipt : WebRefundDueReason.LateReceipt);
        await db.SaveChangesAsync(token);
        return Result<WebReceiptDetails>.Success(new(receipt.Id, proof.Id, receipt.Amount, due, receipt.MoneyTransactionId));
    }
}
