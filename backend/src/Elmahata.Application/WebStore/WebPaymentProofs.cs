using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebProofRejectRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record WebProofDetails(long Id, Guid OrderId, long DestinationWalletId, decimal DeclaredAmount,
    string TransferReference, WebPaymentProofStatus Status, DateTime SubmittedAtUtc, DateTime? ReviewedAtUtc, string? DecisionReason);
public sealed record WebProofWallet(long Id, string Name, string Destination);

public interface IWebProofImageSanitizer
{
    byte[]? Sanitize(byte[] bytes);
}

public sealed class WebPaymentProofs(IAppDbContext db, IClock clock, ICurrentUser staff, WebBranchScope scope,
    WebRequestReplay replay, WebPaymentProofMedia media, IWebProofImageSanitizer sanitizer, IFileHasher hasher)
{
    public const int MaxImageBytes = WebImageValidation.MaxBytes;
    private static readonly Error Missing = Error.NotFound("إثبات الدفع أو الطلب غير متاح.", "web_proof_not_found");
    private static readonly Error Closed = Error.Conflict("حالة الطلب لا تسمح بتقديم إثبات.", "web_proof_order_closed");
    private static readonly Error BadImage = Error.Validation("ارفع صورة PNG أو JPEG صالحة.", "web_image_invalid");

    public async Task<Result<WebProofDetails>> SubmitAsync(WebStoreAccess owner, Guid id, string key, long wallet, decimal amount,
        string reference, byte[] bytes, CancellationToken token)
    {
        var original = reference.Trim();
        var normalized = original.Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        if (wallet < 1 || amount <= 0 || amount > 9_999_999_999_999_999.99m || Money.Round2(amount) != amount ||
            original.Length is 0 or > 100 || normalized.Length > 100 || original.Any(char.IsControl))
        {
            return Result<WebProofDetails>.Failure(Error.Validation("راجع قيمة التحويل والمرجع والمحفظة.", "web_proof_invalid"));
        }

        if (WebImageValidation.Detect(bytes) is null) return Result<WebProofDetails>.Failure(BadImage);
        var request = JsonSerializer.SerializeToUtf8Bytes(new { OrderId = id, wallet, Amount = amount.ToString("0.00", CultureInfo.InvariantCulture),
            Reference = original, Image = hasher.Hash(bytes) });
        var result = await replay.ExecuteAsync(owner, "submit-payment-proof", key, request, async () =>
        {
            var order = await OwnedOrderAsync(owner, id, token);
            if (order is null) return Result<WebRequestResult>.Failure(Missing);
            if (order.Status != WebOrderStatus.PendingReview || order.ExpiresAtUtc <= clock.UtcNow)
                return Result<WebRequestResult>.Failure(Closed);

            if (!await Wallets(owner.BranchId).AnyAsync(row => row.Id == wallet, token))
                return Result<WebRequestResult>.Failure(Error.NotFound("محفظة الاستلام غير متاحة.", "web_proof_wallet_unavailable"));

            if (await db.WebPaymentProofs.AnyAsync(row => row.BranchId == order.BranchId && row.OrderId == order.Id &&
                row.DestinationWalletId == wallet && row.NormalizedReference == normalized && row.Status == WebPaymentProofStatus.Pending, token))
                return Result<WebRequestResult>.Failure(Error.Conflict("فيه إثبات معلّق لنفس المرجع.", "web_proof_reference_pending"));

            var clean = sanitizer.Sanitize(bytes);
            if (clean is null) return Result<WebRequestResult>.Failure(BadImage);
            var stored = await media.StoreAsync(owner, clean, token);
            if (stored.IsFailure) return Result<WebRequestResult>.Failure(stored.Error);

            var proof = new WebPaymentProof
            {
                BranchId = order.BranchId, OrderId = order.Id, MediaId = stored.Value, DestinationWalletId = wallet,
                DeclaredAmount = amount, TransferReference = original, NormalizedReference = normalized,
                SubmittedAtUtc = clock.UtcNow, Status = WebPaymentProofStatus.Pending,
            };
            db.WebPaymentProofs.Add(proof);
            await db.SaveChangesAsync(token);
            AddEvent(proof, null);
            return Result<WebRequestResult>.Success(new(proof.Id, 201));
        }, token, consistentReads: true);

        if (result.IsFailure) return Result<WebProofDetails>.Failure(result.Error);
        var linked = await OwnedOrderAsync(owner, id, token);
        var saved = linked is null ? null : await db.WebPaymentProofs.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == owner.BranchId && row.OrderId == linked.Id && row.Id == result.Value.ResourceId, token);
        return saved is null ? Result<WebProofDetails>.Failure(Missing) : Result<WebProofDetails>.Success(ToDetails(saved, id));
    }

    public async Task<Result<IReadOnlyList<WebProofDetails>>> OwnerListAsync(WebStoreAccess owner, Guid id, CancellationToken token)
    {
        var order = await OwnedOrderAsync(owner, id, token);
        if (order is null) return Result<IReadOnlyList<WebProofDetails>>.Failure(Missing);
        var proofs = await db.WebPaymentProofs.AsNoTracking().Where(row => row.BranchId == owner.BranchId && row.OrderId == order.Id)
            .OrderByDescending(row => row.Id).Take(100).ToListAsync(token);
        return Result<IReadOnlyList<WebProofDetails>>.Success(proofs.Select(row => ToDetails(row, id)).ToArray());
    }

    public async Task<Result<IReadOnlyList<WebProofWallet>>> WalletsAsync(WebStoreAccess owner, Guid id, CancellationToken token)
    {
        if (await OwnedOrderAsync(owner, id, token) is null)
            return Result<IReadOnlyList<WebProofWallet>>.Failure(Missing);
        var wallets = await Wallets(owner.BranchId).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new WebProofWallet(row.Id, row.Name, row.WalletKey!)).ToListAsync(token);
        return Result<IReadOnlyList<WebProofWallet>>.Success(wallets);
    }

    public async Task<IReadOnlyList<WebProofDetails>> ReviewAsync(int branch, long? orderId, long? after, CancellationToken token)
    {
        RequireStaff(branch);
        return await (from proof in db.WebPaymentProofs.AsNoTracking()
                      join order in db.WebOrders.AsNoTracking() on proof.OrderId equals order.Id
                      where proof.BranchId == branch && order.BranchId == branch && proof.Id > (after ?? 0) &&
                          (orderId == null ? proof.Status == WebPaymentProofStatus.Pending : proof.OrderId == orderId)
                      orderby proof.Id
                      select new WebProofDetails(proof.Id, order.PublicId, proof.DestinationWalletId, proof.DeclaredAmount,
                          proof.TransferReference, proof.Status, proof.SubmittedAtUtc, proof.ReviewedAtUtc, proof.DecisionReason))
            .Take(100).ToListAsync(token);
    }

    public async Task<Result<WebStoredImage>> ReviewImageAsync(int branch, long id, CancellationToken token)
    {
        RequireStaff(branch);
        var image = await (from proof in db.WebPaymentProofs.AsNoTracking()
                           join content in db.WebPaymentProofContents.AsNoTracking() on proof.MediaId equals content.MediaId
                           where proof.Id == id && proof.BranchId == branch &&
                               content.Media.BranchId == branch && content.Media.Purpose == WebMediaPurpose.PaymentProof
                           select new WebStoredImage(content.Media.ContentType, content.Bytes)).SingleOrDefaultAsync(token);
        return image is null ? Result<WebStoredImage>.Failure(Missing) : Result<WebStoredImage>.Success(image);
    }

    public async Task<Result> RejectAsync(int branch, long id, string reason, CancellationToken token)
    {
        RequireStaff(branch);
        var proof = await db.WebPaymentProofs.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token);
        if (proof is null) return Result.Failure(Missing);
        if (proof.Status != WebPaymentProofStatus.Pending)
            return Result.Failure(Error.Conflict("الإثبات اتراجع بالفعل.", "web_proof_reviewed"));

        proof.Status = WebPaymentProofStatus.Rejected;
        proof.ReviewedById = staff.UserId;
        proof.ReviewedAtUtc = clock.UtcNow;
        proof.DecisionReason = reason.Trim();
        AddEvent(proof, staff.UserId);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private async Task<WebOrder?> OwnedOrderAsync(WebStoreAccess owner, Guid id, CancellationToken token)
    {
        if (!ReferenceEquals(scope.Access, owner)) throw new InvalidOperationException("Proof access requires a validated owner.");
        var order = await db.WebOrders.AsNoTracking().SingleOrDefaultAsync(row => row.BranchId == owner.BranchId && row.PublicId == id, token);
        return order is not null && owner.Owns(order.BranchId, order.AccountId, order.GuestSessionId) ? order : null;
    }

    private IQueryable<MoneyAccount> Wallets(int branch) => db.MoneyAccounts.AsNoTracking().Where(row =>
        row.BranchId == branch && row.IsActive && row.Kind == AccountKind.Wallet && row.WalletKey != null &&
        db.PaymentMethods.Any(method => method.Id == row.PaymentMethodId && method.IsActive && method.Kind == PaymentMethodKind.Wallet));

    private void RequireStaff(int branch)
    {
        if (staff.UserId is null || scope.BranchId != branch) throw new InvalidOperationException("Proof review requires a staff branch.");
    }

    private void AddEvent(WebPaymentProof proof, int? actor) => db.WebPaymentProofEvents.Add(new WebPaymentProofEvent
    {
        BranchId = proof.BranchId, ProofId = proof.Id, Status = proof.Status, StaffId = actor,
        Reason = proof.DecisionReason, OccurredAtUtc = clock.UtcNow,
    });

    private static WebProofDetails ToDetails(WebPaymentProof row, Guid order) => new(row.Id, order, row.DestinationWalletId,
        row.DeclaredAmount, row.TransferReference, row.Status, row.SubmittedAtUtc, row.ReviewedAtUtc, row.DecisionReason);
}
