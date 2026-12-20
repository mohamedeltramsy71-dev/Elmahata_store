using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Common;
using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.ServiceProviders;

public sealed class ServiceDays(IAppDbContext db, ICurrentUser user, IClock clock, IBusinessCalendarProvider calendars,
    IServiceProviderRowLocks locks, IActivityLogger activity)
{
    private static readonly Error MachineMissing = Error.NotFound("ماكينة الخدمة غير موجودة.", "service_machine_not_found");
    private static readonly Error MachineChanged = Error.Conflict("تم تعديل الماكينة. حدّث البيانات قبل الإقفال.", "service_machine_changed");
    private static readonly Error MachineStopped = Error.Conflict("الماكينة أو الشركة موقوفة.", "service_machine_stopped");
    private static readonly Error Closed = Error.Conflict("يوم العمل مقفل بالفعل.", "service_day_already_closed");
    private static readonly Error InvalidDate = Error.Validation("تاريخ القراءة خارج نطاق تشغيل الماكينة.", "service_invalid_business_date");

    public async Task<Result<ServiceDayDetails>> PreviewAsync(long machineId, DateOnly date, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var machine = await db.ServiceMachines.AsNoTracking().SingleOrDefaultAsync(row => row.Id == machineId, token);
        if (machine is null) return Result<ServiceDayDetails>.Failure(MachineMissing);
        var calendar = await calendars.GetAsync(token);
        var today = calendar.GetBusinessDate(clock.UtcNow);
        var lastDate = machine.RetiredOn is { } retiredOn && retiredOn < today ? retiredOn : today;
        if (date < machine.StartDate || date > lastDate) return Result<ServiceDayDetails>.Failure(InvalidDate);

        var firstMissing = await FirstMissingAsync(machine, lastDate, token);
        var closed = await LatestClosureAsync(machine, date, token);
        ServiceDayDetails details;
        if (closed is not null)
        {
            details = ClosedDetails(machine, closed, firstMissing);
        }
        else
        {
            var balance = await ReadBalanceAsync(machine, date, firstMissing, token);
            details = new ServiceDayDetails(date, machine.Id, machine.ProviderId, machine.RowVersion, balance.Status,
                balance.OpeningBalance, balance.NetTopUps, balance.AvailableBeforeUsage, null, null, null, firstMissing);
        }

        await transaction.CommitAsync(token);
        return Result<ServiceDayDetails>.Success(details);
    }

    public async Task<Result<ServiceDayDetails>> CloseAsync(long machineId, DateOnly date, CloseServiceDayRequest request,
        CancellationToken token)
    {
        if (request.OperationId == Guid.Empty) return Result<ServiceDayDetails>.Failure(Error.Validation("معرّف العملية مطلوب."));
        if (!ValidReading(request)) return Result<ServiceDayDetails>.Failure(Error.Validation("أكد عدم وجود حركة أو أدخل قراءة غير سالبة بدقة القرش."));
        if (user.UserId is not { } actor) return Result<ServiceDayDetails>.Failure(Error.Unauthorized("تعذر تحديد المستخدم الحالي."));

        var key = await db.ServiceMachines.AsNoTracking().Where(row => row.Id == machineId)
            .Select(row => new { row.BranchId, row.ProviderId }).SingleOrDefaultAsync(token);
        if (key is null) return Result<ServiceDayDetails>.Failure(MachineMissing);

        // The idempotency filter owns the transaction, including the operation, closure and audit record.
        await locks.CompanyAsync(key.BranchId, key.ProviderId, exclusive: false, token);
        await locks.MachineAsync(key.BranchId, machineId, token);
        var company = await db.ServiceProviders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.BranchId == key.BranchId && row.Id == key.ProviderId, token);
        var machine = await db.ServiceMachines.SingleOrDefaultAsync(row => row.BranchId == key.BranchId && row.Id == machineId, token);
        if (company is null || machine is null) return Result<ServiceDayDetails>.Failure(MachineMissing);

        var prior = await db.ServiceOperations.AsNoTracking()
            .Where(row => row.BranchId == key.BranchId && row.OperationId == request.OperationId)
            .Select(row => new { row.MachineId, row.BusinessDate }).SingleOrDefaultAsync(token);
        if (prior is not null)
        {
            var message = prior.MachineId == machineId
                ? $"معرّف العملية مستخدم. راجع /api/v1/service-machines/{machineId}/days/{prior.BusinessDate:yyyy-MM-dd}."
                : "معرّف العملية مستخدم. استخدم معرّفًا جديدًا.";
            return Result<ServiceDayDetails>.Failure(Error.Conflict(message, "service_operation_id_used"));
        }

        if (company.DisabledAtUtc is not null || machine.RetiredOn is not null) return Result<ServiceDayDetails>.Failure(MachineStopped);
        if (!machine.RowVersion.AsSpan().SequenceEqual(request.RowVersion)) return Result<ServiceDayDetails>.Failure(MachineChanged);
        var calendar = await calendars.GetAsync(token);
        var now = clock.UtcNow;
        var today = calendar.GetBusinessDate(now);
        if (date < machine.StartDate || date > today) return Result<ServiceDayDetails>.Failure(InvalidDate);

        await locks.ClosuresAsync(key.BranchId, machineId, [date], token);
        if (await Closures(machine).AnyAsync(row => row.BusinessDate == date, token))
            return Result<ServiceDayDetails>.Failure(Closed);

        var firstMissing = await FirstMissingAsync(machine, date, token);
        if (firstMissing != date)
        {
            return Result<ServiceDayDetails>.Failure(Error.Conflict(
                $"أقفل يوم العمل الناقص {firstMissing:yyyy-MM-dd} أولًا.", "service_missing_prior_close"));
        }

        var balance = await ReadBalanceAsync(machine, date, firstMissing, token);
        if (request.NoMovement && await TopUps(machine, date).AnyAsync(token))
            return Result<ServiceDayDetails>.Failure(Error.Conflict("اليوم يحتوي على حركات توريد أو عكس.", "service_day_has_movement"));

        var reading = request.NoMovement ? balance.OpeningBalance!.Value : request.ClosingBalance!.Value;
        if (reading > balance.AvailableBeforeUsage)
            return Result<ServiceDayDetails>.Failure(Error.Validation("قراءة الإقفال تتجاوز الرصيد المتاح.", "service_reading_above_available"));

        ServiceDayClosure snapshot;
        try { snapshot = balance.Close(reading, date); }
        catch (ArgumentOutOfRangeException)
        {
            return Result<ServiceDayDetails>.Failure(Error.Validation("الاستهلاك خارج النطاق المسموح.", "service_consumption_out_of_range"));
        }

        var operation = new ServiceOperation
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationId = request.OperationId,
            BusinessDate = date, Kind = ServiceOperationKind.CloseDay, ActorId = actor, RecordedAtUtc = now,
            ProviderNameSnapshot = company.Name, MachineNameSnapshot = machine.DisplayName,
        };
        db.ServiceOperations.Add(operation);
        machine.LastActivityAtUtc = now;
        db.Entry(machine).Property(row => row.LastActivityAtUtc).IsModified = true;
        await db.SaveChangesAsync(token);

        var closure = new ServiceDayClosureRevision
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationRowId = operation.Id,
            BusinessDate = date, Revision = 1, OpeningBalance = snapshot.OpeningBalance,
            ClosingBalance = snapshot.ClosingBalance, NetTopUps = snapshot.NetTopUps,
        };
        db.ServiceDayClosures.Add(closure);
        activity.Add(new ActivityEntry(ActivityActions.ServiceDayClosed, nameof(ServiceOperation),
            operation.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor, machine.BranchId),
            NewValues = new { operation.OperationId, operation.MachineId, date, snapshot.OpeningBalance,
                snapshot.NetTopUps, snapshot.ClosingBalance, snapshot.ConsumedAmount, request.NoMovement },
        });
        await db.SaveChangesAsync(token);
        var nextMissing = await FirstMissingAsync(machine, today, token);
        return Result<ServiceDayDetails>.Success(ClosedDetails(machine, closure, nextMissing));
    }

    public async Task<Result<ServiceCorrectionResult>> CorrectAsync(long machineId, DateOnly date, CorrectServiceDayRequest request,
        CancellationToken token)
    {
        if (request.OperationId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Trim().Length > 300 || request.Reference?.Trim().Length > 100
            || request.OriginalTopUpId <= 0
            || (request.OriginalTopUpId is null && request.NewTopUpAmount is null && request.ClosingBalance is null))
            return Result<ServiceCorrectionResult>.Failure(Error.Validation("اذكر سبب التصحيح وحدد التغيير المطلوب."));
        if (request.ClosingBalance is decimal reading && !ValidAmount(reading))
            return Result<ServiceCorrectionResult>.Failure(Error.Validation("قراءة الإقفال غير صالحة."));
        if (request.NewTopUpAmount is decimal amount && (!ValidAmount(amount) || amount == 0m))
            return Result<ServiceCorrectionResult>.Failure(Error.Validation("أدخل مبلغ توريد موجبًا بدقة القرش."));
        if (user.UserId is not { } actor)
            return Result<ServiceCorrectionResult>.Failure(Error.Unauthorized("تعذر تحديد المستخدم الحالي."));

        var key = await db.ServiceMachines.AsNoTracking().Where(row => row.Id == machineId)
            .Select(row => new { row.BranchId, row.ProviderId }).SingleOrDefaultAsync(token);
        if (key is null) return Result<ServiceCorrectionResult>.Failure(MachineMissing);

        await locks.CompanyAsync(key.BranchId, key.ProviderId, exclusive: false, token);
        await locks.MachineAsync(key.BranchId, machineId, token);
        var company = await db.ServiceProviders.AsNoTracking()
            .SingleOrDefaultAsync(row => row.BranchId == key.BranchId && row.Id == key.ProviderId, token);
        var machine = await db.ServiceMachines.SingleOrDefaultAsync(row => row.BranchId == key.BranchId && row.Id == machineId, token);
        if (company is null || machine is null) return Result<ServiceCorrectionResult>.Failure(MachineMissing);

        var prior = await db.ServiceOperations.AsNoTracking()
            .Where(row => row.BranchId == key.BranchId && row.OperationId == request.OperationId)
            .Select(row => new { row.MachineId, row.BusinessDate }).SingleOrDefaultAsync(token);
        if (prior is not null)
        {
            var message = prior.MachineId == machineId
                ? $"معرّف العملية مستخدم. راجع /api/v1/service-machines/{machineId}/days/{prior.BusinessDate:yyyy-MM-dd}."
                : "معرّف العملية مستخدم. استخدم معرّفًا جديدًا.";
            return Result<ServiceCorrectionResult>.Failure(Error.Conflict(message, "service_operation_id_used"));
        }

        if (!machine.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
            return Result<ServiceCorrectionResult>.Failure(MachineChanged);
        var calendar = await calendars.GetAsync(token);
        var now = clock.UtcNow;
        var today = calendar.GetBusinessDate(now);
        var lastDate = machine.RetiredOn is { } retired && retired < today ? retired : today;
        if (date < machine.StartDate || date > lastDate) return Result<ServiceCorrectionResult>.Failure(InvalidDate);

        var topUps = TopUps(machine, date);
        ServiceTopUp? original = null;
        if (request.OriginalTopUpId is { } originalId)
        {
            await locks.TopUpAsync(key.BranchId, machineId, date, originalId, token);
            original = await topUps.SingleOrDefaultAsync(row => row.Id == originalId, token);
            if (original is null)
                return Result<ServiceCorrectionResult>.Failure(Error.NotFound("التوريد الأصلي غير موجود في هذا اليوم.", "service_top_up_not_found"));
            if (original.SignedAmount <= 0m || await topUps.AnyAsync(row => row.ReversalOfId == originalId, token))
                return Result<ServiceCorrectionResult>.Failure(Error.Conflict("التوريد غير قابل للعكس أو سبق عكسه.", "service_top_up_already_reversed"));
        }

        var followingDate = request.ClosingBalance is not null && date < lastDate ? date.AddDays(1) : (DateOnly?)null;
        await locks.ClosuresAsync(key.BranchId, machineId, followingDate is { } next ? [date, next] : [date], token);
        var existing = await LatestClosureAsync(machine, date, token);
        if (existing is null && request.ClosingBalance is not null)
            return Result<ServiceCorrectionResult>.Failure(Error.Conflict("أقفل اليوم قبل تصحيح قراءة الإقفال.", "service_day_not_closed"));

        var currentNet = await topUps.SumAsync(row => row.SignedAmount, token);
        decimal net;
        try
        {
            net = original is null && request.NewTopUpAmount is null ? currentNet
                : ServiceBalanceRules.CorrectNetTopUps(currentNet, original?.SignedAmount, request.NewTopUpAmount);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result<ServiceCorrectionResult>.Failure(Error.Validation("صافي توريدات اليوم خارج النطاق المسموح."));
        }

        if (net == currentNet && (request.ClosingBalance is null || request.ClosingBalance == existing?.ClosingBalance))
            return Result<ServiceCorrectionResult>.Failure(Error.Validation("التصحيح لا يغير التوريدات أو قراءة الإقفال.", "service_correction_no_change"));

        var revisions = new List<ServiceDayClosureRevision>();
        if (existing is not null)
        {
            var following = followingDate is { } followingDay ? await LatestClosureAsync(machine, followingDay, token) : null;
            ServiceDayCorrection corrected;
            try
            {
                corrected = ServiceBalanceRules.CorrectClosedDay(Snapshot(existing), net,
                    request.ClosingBalance ?? existing.ClosingBalance, following is null ? null : Snapshot(following), machine.RetiredOn);
            }
            catch (InvalidOperationException)
            {
                return Result<ServiceCorrectionResult>.Failure(Error.Conflict(
                    "التصحيح يجعل قراءة اليوم أو اليوم التالي غير صالحة.", "service_correction_invalid_balance"));
            }
            catch (ArgumentOutOfRangeException)
            {
                return Result<ServiceCorrectionResult>.Failure(Error.Validation("الاستهلاك المصحح خارج النطاق المسموح."));
            }

            revisions.Add(NextRevision(existing, corrected.Day));
            if (corrected.FollowingDay is { } revisedFollowing && following is not null)
                revisions.Add(NextRevision(following, revisedFollowing));
        }

        // The idempotency filter commits both saves or rolls back the entire correction.
        var operation = new ServiceOperation
        {
            BranchId = machine.BranchId, MachineId = machine.Id, OperationId = request.OperationId,
            BusinessDate = date, Kind = ServiceOperationKind.Correction, ActorId = actor, RecordedAtUtc = now,
            Reason = request.Reason.Trim(), Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim(),
            ProviderNameSnapshot = company.Name, MachineNameSnapshot = machine.DisplayName,
        };
        db.ServiceOperations.Add(operation);
        machine.LastActivityAtUtc = now;
        db.Entry(machine).Property(row => row.LastActivityAtUtc).IsModified = true;
        await db.SaveChangesAsync(token);

        var entries = new List<ServiceTopUp>();
        if (original is not null)
            entries.Add(NewCorrectionTopUp(operation, 1, -original.SignedAmount, original.Id));
        if (request.NewTopUpAmount is { } newAmount)
            entries.Add(NewCorrectionTopUp(operation, (byte)(entries.Count + 1), newAmount, null));
        foreach (var entry in entries)
            db.ServiceTopUps.Add(entry);
        foreach (var revision in revisions)
        {
            revision.OperationRowId = operation.Id;
            db.ServiceDayClosures.Add(revision);
        }

        activity.Add(new ActivityEntry(ActivityActions.ServiceDayCorrected, nameof(ServiceOperation),
            operation.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor, machine.BranchId), Reason = operation.Reason,
            OldValues = new { netTopUps = currentNet, closingBalance = existing?.ClosingBalance, originalTopUpId = original?.Id },
            NewValues = new { operation.OperationId, operation.Reference, operation.MachineId, date, netTopUps = net,
                closingBalance = request.ClosingBalance ?? existing?.ClosingBalance, request.NewTopUpAmount,
                revisedDays = revisions.Select(row => new { row.BusinessDate, row.Revision, row.SupersedesId }).ToArray() },
        });
        await db.SaveChangesAsync(token);
        return Result<ServiceCorrectionResult>.Success(new ServiceCorrectionResult(operation.OperationId, operation.Id,
            machine.Id, date, net, machine.RowVersion,
            entries.Select(row => new ServiceTopUpDetails(row.Id, row.MachineId, operation.OperationId, row.BusinessDate,
                row.SignedAmount, row.ReversalOfId, actor, now, operation.Reference, operation.Reason)).ToArray(),
            revisions.Select(row => new ServiceCorrectedClosure(row.Id, row.BusinessDate, row.Revision, row.SupersedesId,
                row.OpeningBalance, row.NetTopUps, row.ClosingBalance, row.ConsumedAmount)).ToArray()));
    }

    private static bool ValidAmount(decimal amount) => amount is >= 0m and <= 9_999_999_999_999_999.99m
        && amount == Money.Round2(amount);

    private static ServiceDayClosure Snapshot(ServiceDayClosureRevision revision) =>
        new ServiceDayBalance(revision.BusinessDate, revision.OpeningBalance, revision.NetTopUps)
            .Close(revision.ClosingBalance, revision.BusinessDate);

    private static ServiceDayClosureRevision NextRevision(ServiceDayClosureRevision previous, ServiceDayClosure current) => new()
    {
        BranchId = previous.BranchId, MachineId = previous.MachineId, BusinessDate = previous.BusinessDate,
        Revision = checked(previous.Revision + 1), SupersedesId = previous.Id,
        OpeningBalance = current.OpeningBalance, NetTopUps = current.NetTopUps, ClosingBalance = current.ClosingBalance,
    };

    private static ServiceTopUp NewCorrectionTopUp(ServiceOperation operation, byte line, decimal signedAmount, long? reversalOf) =>
        new()
        {
            BranchId = operation.BranchId, MachineId = operation.MachineId, BusinessDate = operation.BusinessDate,
            OperationRowId = operation.Id, LineNo = line, SignedAmount = signedAmount, ReversalOfId = reversalOf,
        };

    private async Task<ServiceDayBalance> ReadBalanceAsync(ServiceMachine machine, DateOnly date, DateOnly? firstMissing,
        CancellationToken token)
    {
        var net = await TopUps(machine, date).SumAsync(row => row.SignedAmount, token);
        decimal? opening = null;
        if (date == machine.StartDate)
        {
            opening = machine.InitialBalance;
        }
        else if (firstMissing is null || firstMissing >= date)
        {
            var previous = await LatestClosureAsync(machine, date.AddDays(-1), token);
            opening = previous?.ClosingBalance;
        }

        return new ServiceDayBalance(date, opening, net);
    }

    private async Task<DateOnly?> FirstMissingAsync(ServiceMachine machine, DateOnly through, CancellationToken token)
    {
        var expected = machine.StartDate.DayNumber;
        var last = through.DayNumber;
        var closedDates = Closures(machine).Where(row => row.BusinessDate >= machine.StartDate && row.BusinessDate <= through)
            .Select(row => row.BusinessDate).Distinct().OrderBy(date => date);
        await foreach (var closedDate in closedDates.AsAsyncEnumerable().WithCancellation(token))
        {
            if (closedDate.DayNumber != expected) break;
            expected++;
        }

        return expected <= last ? DateOnly.FromDayNumber(expected) : null;
    }

    private IQueryable<ServiceDayClosureRevision> Closures(ServiceMachine machine) => db.ServiceDayClosures.AsNoTracking()
        .Where(row => row.BranchId == machine.BranchId && row.MachineId == machine.Id);

    private IQueryable<ServiceTopUp> TopUps(ServiceMachine machine, DateOnly date) => db.ServiceTopUps.AsNoTracking()
        .Where(row => row.BranchId == machine.BranchId && row.MachineId == machine.Id && row.BusinessDate == date);

    private Task<ServiceDayClosureRevision?> LatestClosureAsync(ServiceMachine machine, DateOnly date, CancellationToken token) =>
        Closures(machine).Where(row => row.BusinessDate == date).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(token);

    private static bool ValidReading(CloseServiceDayRequest request) => request.NoMovement
        ? request.ClosingBalance is null
        : request.ClosingBalance is decimal amount && amount is >= 0m and <= 9_999_999_999_999_999.99m
            && amount == Money.Round2(amount);

    private static ServiceDayDetails ClosedDetails(ServiceMachine machine, ServiceDayClosureRevision closed, DateOnly? firstMissing) =>
        new(closed.BusinessDate, machine.Id, machine.ProviderId, machine.RowVersion, ServiceDayStatus.Closed,
            closed.OpeningBalance, closed.NetTopUps, closed.OpeningBalance + closed.NetTopUps,
            closed.ClosingBalance, closed.ConsumedAmount, closed.Revision, firstMissing);
}
