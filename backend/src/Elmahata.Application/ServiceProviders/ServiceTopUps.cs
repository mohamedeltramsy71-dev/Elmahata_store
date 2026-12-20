using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.ServiceProviders;

public sealed class ServiceTopUps(IAppDbContext db, ICurrentUser user, IClock clock,
    IBusinessCalendarProvider calendars, IServiceProviderRowLocks locks, IActivityLogger activity)
{
    private static readonly Error MachineMissing = Error.NotFound("ماكينة الخدمة غير موجودة.", "service_machine_not_found");
    private static readonly Error OriginalMissing = Error.NotFound("التوريد الأصلي غير موجود.", "service_top_up_not_found");
    private static readonly Error AlreadyReversed = Error.Conflict("التوريد غير قابل للعكس أو سبق عكسه.", "service_top_up_already_reversed");
    private static readonly Error AlreadyClosed = Error.Conflict("يوم العمل مقفل. استخدم مسار التصحيح.", "service_day_already_closed");
    private static readonly Error MachineChanged = Error.Conflict("تم تعديل الماكينة. حدّث البيانات قبل الحفظ.", "service_machine_changed");
    private static readonly Error MachineStopped = Error.Conflict("الماكينة أو الشركة موقوفة.", "service_machine_stopped");
    private static readonly Error InvalidDate = Error.Validation("تاريخ الحركة خارج نطاق تشغيل الماكينة.", "service_invalid_business_date");

    public async Task<Result<ServiceTopUpHistory>> ListAsync(long machineId, ServiceTopUpQuery query, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var machine = await db.ServiceMachines.AsNoTracking().SingleOrDefaultAsync(row => row.Id == machineId, token);
        if (machine is null) return Result<ServiceTopUpHistory>.Failure(MachineMissing);
        var calendar = await calendars.GetAsync(token);
        var date = query.Date ?? machine.RetiredOn ?? calendar.Today;
        if (date < machine.StartDate || date > calendar.Today || date > machine.RetiredOn)
            return Result<ServiceTopUpHistory>.Failure(InvalidDate);

        var rows = ForMachine(machine).Where(row => row.BusinessDate == date);
        var total = await rows.CountAsync(token);
        var net = await rows.SumAsync(row => row.SignedAmount, token);
        var entries = await (
            from row in rows
            join operation in db.ServiceOperations.AsNoTracking()
                on new { row.BranchId, row.MachineId, Id = row.OperationRowId } equals new { operation.BranchId, operation.MachineId, operation.Id }
            orderby row.Id
            select new ServiceTopUpDetails(row.Id, row.MachineId, operation.OperationId, row.BusinessDate,
                row.SignedAmount, row.ReversalOfId, operation.ActorId, operation.RecordedAtUtc, operation.Reference, operation.Reason))
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(token);
        await transaction.CommitAsync(token);
        return Result<ServiceTopUpHistory>.Success(new ServiceTopUpHistory(date, net, machine.RowVersion,
            new PagedResult<ServiceTopUpDetails>(entries, query.Page, query.PageSize, total)));
    }

    public Task<Result<ServiceTopUpResult>> RecordAsync(long machineId, RecordServiceTopUpRequest request, CancellationToken token)
    {
        decimal amount;
        try { amount = ServiceBalanceRules.RecordTopUp(request.Amount ?? 0m); }
        catch (ArgumentOutOfRangeException)
        {
            return Task.FromResult(Result<ServiceTopUpResult>.Failure(Error.Validation("أدخل مبلغًا موجبًا بدقة لا تتجاوز القرش.")));
        }

        return WriteAsync(machineId, request, amount, originalId: null, request.Reason, token);
    }

    public Task<Result<ServiceTopUpResult>> ReverseAsync(long machineId, long originalId, ReverseServiceTopUpRequest request,
        CancellationToken token) =>
        string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 300
            ? Task.FromResult(Result<ServiceTopUpResult>.Failure(Error.Validation("أدخل سببًا صالحًا لعكس التوريد.")))
            : WriteAsync(machineId, request, null, originalId, request.Reason, token);

    private async Task<Result<ServiceTopUpResult>> WriteAsync(long machineId, ServiceTopUpOperationRequest request,
        decimal? amount, long? originalId, string? reason, CancellationToken token)
    {
        if (request.OperationId == Guid.Empty) return Result<ServiceTopUpResult>.Failure(Error.Validation("معرّف العملية مطلوب."));
        if (user.UserId is not { } actor) return Result<ServiceTopUpResult>.Failure(Error.Unauthorized("تعذر تحديد المستخدم الحالي."));
        var key = await db.ServiceMachines.AsNoTracking().Where(row => row.Id == machineId)
            .Select(row => new { row.BranchId, row.ProviderId }).SingleOrDefaultAsync(token);
        if (key is null) return Result<ServiceTopUpResult>.Failure(MachineMissing);

        // The idempotency filter owns the transaction and rolls back both saves on failure.
        await locks.CompanyAsync(key.BranchId, key.ProviderId, exclusive: false, token);
        await locks.MachineAsync(key.BranchId, machineId, token);
        var company = await db.ServiceProviders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.BranchId == key.BranchId && row.Id == key.ProviderId, token);
        var machine = await db.ServiceMachines.SingleOrDefaultAsync(row => row.BranchId == key.BranchId && row.Id == machineId, token);
        if (company is null || machine is null) return Result<ServiceTopUpResult>.Failure(MachineMissing);

        var priorMachine = await db.ServiceOperations.AsNoTracking()
            .Where(row => row.BranchId == key.BranchId && row.OperationId == request.OperationId)
            .Select(row => (long?)row.MachineId).SingleOrDefaultAsync(token);
        if (priorMachine is not null)
        {
            var message = priorMachine == machine.Id
                ? $"معرّف العملية مستخدم. راجع /api/v1/service-machines/{machine.Id}/top-ups."
                : "معرّف العملية مستخدم. استخدم معرّفًا جديدًا.";
            return Result<ServiceTopUpResult>.Failure(Error.Conflict(message, "service_operation_id_used"));
        }

        if (company.DisabledAtUtc is not null || machine.RetiredOn is not null) return Result<ServiceTopUpResult>.Failure(MachineStopped);
        if (!machine.RowVersion.AsSpan().SequenceEqual(request.RowVersion)) return Result<ServiceTopUpResult>.Failure(MachineChanged);

        var calendar = await calendars.GetAsync(token);
        var now = clock.UtcNow;
        var today = calendar.GetBusinessDate(now);
        var date = today;
        var rows = ForMachine(machine);
        ServiceTopUp? original = null;
        if (originalId is { } id)
        {
            var originalDate = await rows.Where(row => row.Id == id).Select(row => (DateOnly?)row.BusinessDate)
                .SingleOrDefaultAsync(token);
            if (originalDate is null) return Result<ServiceTopUpResult>.Failure(OriginalMissing);
            date = originalDate.Value;
            await locks.TopUpAsync(key.BranchId, machineId, date, id, token);
            original = await rows.SingleOrDefaultAsync(row => row.Id == id, token);
            if (original is null) return Result<ServiceTopUpResult>.Failure(OriginalMissing);
            if (original.SignedAmount <= 0m || await rows.AnyAsync(row => row.ReversalOfId == id, token))
                return Result<ServiceTopUpResult>.Failure(AlreadyReversed);
        }

        if (date < machine.StartDate || date > today) return Result<ServiceTopUpResult>.Failure(InvalidDate);
        await locks.ClosuresAsync(key.BranchId, machineId, [date], token);
        if (await db.ServiceDayClosures.AnyAsync(row => row.BranchId == key.BranchId && row.MachineId == machineId
                && row.BusinessDate == date, token))
            return Result<ServiceTopUpResult>.Failure(AlreadyClosed);

        var net = await rows.Where(row => row.BusinessDate == date).SumAsync(row => row.SignedAmount, token);
        try { net = ServiceBalanceRules.CorrectNetTopUps(net, original?.SignedAmount, amount); }
        catch (ArgumentOutOfRangeException)
        {
            return Result<ServiceTopUpResult>.Failure(Error.Validation("صافي توريدات اليوم خارج النطاق المسموح."));
        }

        var operation = new ServiceOperation
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationId = request.OperationId,
            Kind = original is null ? ServiceOperationKind.TopUp : ServiceOperationKind.Reversal,
            BusinessDate = date, ActorId = actor, RecordedAtUtc = now,
            Reference = Clean(request.Reference), Reason = Clean(reason),
            ProviderNameSnapshot = company.Name, MachineNameSnapshot = machine.DisplayName,
        };
        db.ServiceOperations.Add(operation);
        machine.LastActivityAtUtc = now;
        db.Entry(machine).Property(row => row.LastActivityAtUtc).IsModified = true;
        await db.SaveChangesAsync(token);

        var entry = new ServiceTopUp
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = operation.Id,
            BusinessDate = date, LineNo = 1, SignedAmount = original is null ? amount!.Value : -original.SignedAmount,
            ReversalOfId = original?.Id,
        };
        db.ServiceTopUps.Add(entry);
        activity.Add(new ActivityEntry(original is null ? ActivityActions.ServiceTopUpRecorded : ActivityActions.ServiceTopUpReversed,
            nameof(ServiceOperation), operation.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor, machine.BranchId), Reason = operation.Reason,
            NewValues = new { operation.OperationId, operation.Reference, entry.MachineId, entry.BusinessDate, entry.SignedAmount, entry.ReversalOfId },
        });
        await db.SaveChangesAsync(token);
        return Result<ServiceTopUpResult>.Success(new ServiceTopUpResult(
            new ServiceTopUpDetails(entry.Id, machine.Id, operation.OperationId, date, entry.SignedAmount,
                entry.ReversalOfId, actor, now, operation.Reference, operation.Reason), net, machine.RowVersion));
    }

    private IQueryable<ServiceTopUp> ForMachine(ServiceMachine machine) => db.ServiceTopUps.AsNoTracking()
        .Where(row => row.BranchId == machine.BranchId && row.MachineId == machine.Id);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
