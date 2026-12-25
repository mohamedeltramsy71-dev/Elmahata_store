using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class ResolveWebRefusalRequest
{
    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? LateReceiptDueId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record WebRefusalDetails(long ShipmentReturnId, long OrderId, decimal ChargeAmount,
    decimal AppliedFromPrepayment, decimal AppliedFromLateReceipt, long? ResolutionEventId, long? LateReceiptDueId)
{
    public decimal RemainingForReview => ResolutionEventId is null ? ChargeAmount - AppliedFromPrepayment : 0m;
    public decimal WaivedAmount => ResolutionEventId is null ? 0m : ChargeAmount - AppliedFromPrepayment - AppliedFromLateReceipt;
}

public sealed class WebRefusalResolution(IAppDbContext db, WebBranchScope scope, ShippingOrderLocks shipments,
    IFinanceRowLocks locks, WebOrderPayments payments, ICurrentUser staff, IClock clock)
{
    private static readonly Error Missing = Error.NotFound("تسوية رفض الشحنة غير موجودة.", "web_refusal_not_found");

    public async Task<Result<WebRefusalDetails>> ReadAsync(int branch, long id, CancellationToken token)
    {
        var row = await db.WebRefusalBalances.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == branch && row.ShipmentReturnId == id, token);
        return row is null ? Result<WebRefusalDetails>.Failure(Missing) : Result<WebRefusalDetails>.Success(Details(row));
    }

    public async Task<Result<WebRefusalDetails>> ResolveAsync(int branch, long id, ResolveWebRefusalRequest request, CancellationToken token)
    {
        if (scope.BranchId != branch || staff.UserId is not int actor || db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Refusal resolution requires a staff branch and transaction.");

        string reason = request.Reason.Trim();
        if (id <= 0 || reason.Length is 0 or > 300 || request.LateReceiptDueId is <= 0)
            return Result<WebRefusalDetails>.Failure(Error.Validation("سبب تسوية رفض الشحنة مطلوب.", "web_refusal_resolution_invalid"));

        var shipmentId = await db.ShipmentReturns.AsNoTracking().Where(row => row.BranchId == branch && row.Id == id)
            .Select(row => (long?)row.ShippingOrderId).SingleOrDefaultAsync(token);
        if (shipmentId is null) return Result<WebRefusalDetails>.Failure(Missing);
        var locked = await shipments.AcquireAsync(branch, shipmentId.Value, token);
        if (locked.IsFailure) return Result<WebRefusalDetails>.Failure(locked.Error);
        var balance = await db.WebRefusalBalances.SingleOrDefaultAsync(row => row.BranchId == branch && row.ShipmentReturnId == id, token);
        if (balance is null || locked.Value.Status != ShippingStatus.Returned)
            return Result<WebRefusalDetails>.Failure(Missing);

        decimal remaining = balance.ChargeAmount - balance.AppliedFromPrepayment;
        if (remaining <= 0m || balance.ResolutionEventId.HasValue)
            return Result<WebRefusalDetails>.Failure(Error.Conflict("خسارة الرفض مسوّاة بالفعل.", "web_refusal_already_resolved"));

        if (request.LateReceiptDueId is long dueId)
        {
            await locks.WebRefundDueAsync(branch, dueId, token);
            if (!await db.WebRefundDues.AnyAsync(row => row.Id == dueId && row.BranchId == branch &&
                    row.OrderId == balance.OrderId && row.ReasonKind == WebRefundDueReason.LateReceipt, token) ||
                await payments.RemainingAsync(branch, dueId, token) < remaining)
                return Result<WebRefusalDetails>.Failure(Error.Conflict("فرق القبض المتأخر غير متاح لتسوية التكلفة.", "web_refusal_receipt_unavailable"));
        }

        var source = await db.WebOrderEvents.AsNoTracking().SingleAsync(row => row.BranchId == branch && row.Id == balance.ClosureEventId, token);
        var entry = new WebOrderEvent
        {
            BranchId = branch, OrderId = balance.OrderId, AttemptId = source.AttemptId, EventKey = $"refusal-resolved:{id}",
            Kind = request.LateReceiptDueId.HasValue ? "RefusalAppliedFromLateReceipt" : "RefusalWaived",
            FromStatus = source.ToStatus, ToStatus = source.ToStatus, ActorKind = WebOrderActorKind.Staff,
            StaffId = actor, OccurredAtUtc = clock.UtcNow, Reason = reason,
        };
        db.WebOrderEvents.Add(entry);
        await db.SaveChangesAsync(token);
        balance.ResolutionEventId = entry.Id;
        if (request.LateReceiptDueId is long settledDue)
        {
            balance.LateReceiptDueId = settledDue;
            balance.AppliedFromLateReceipt = remaining;
        }
        await db.SaveChangesAsync(token);
        return Result<WebRefusalDetails>.Success(Details(balance));
    }

    private static WebRefusalDetails Details(WebRefusalBalance row) => new(row.ShipmentReturnId, row.OrderId,
        row.ChargeAmount, row.AppliedFromPrepayment, row.AppliedFromLateReceipt, row.ResolutionEventId, row.LateReceiptDueId);
}
