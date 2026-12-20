using System.Globalization;
using System.Linq.Expressions;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.ServiceProviders;

public sealed class ServiceDirectory(
    IAppDbContext db, StockBranchResolver branches, ICurrentUser user, IClock clock,
    IBusinessCalendarProvider calendars, IServiceProviderRowLocks locks, IActivityLogger activity,
    ISaveConflictDetector conflicts)
{
    private static readonly Error CompanyMissing = Error.NotFound("شركة الخدمات غير موجودة.", "service_company_not_found");
    private static readonly Error MachineMissing = Error.NotFound("ماكينة الخدمة غير موجودة.", "service_machine_not_found");
    private static readonly Error CompanyStopped = Error.Conflict("شركة الخدمات موقوفة.", "service_company_stopped");
    private static readonly Error MachineStopped = Error.Conflict("ماكينة الخدمة موقوفة.", "service_machine_stopped");
    private static readonly Error Stale = Error.Conflict("تم تعديل السجل. حدّث البيانات قبل الحفظ.", "service_directory_changed");
    private static readonly Error DuplicateName = Error.Conflict("اسم شركة الخدمات مستخدم في الفرع.", "service_company_name_taken");
    private static readonly Error DuplicateCode = Error.Conflict("كود الماكينة مستخدم في الفرع.", "service_machine_code_taken");
    private static readonly Error InvalidText = Error.Validation("الاسم أو الكود أو السبب غير صالح.");
    private static readonly Error InvalidBalance = Error.Validation("أدخل رصيدًا غير سالب بدقة لا تتجاوز القرش.");
    private static readonly Error MissingActor = Error.Unauthorized("تعذر تحديد المستخدم الحالي.");
    private static readonly Error MissingRetirementClose = Error.Conflict(
        "استكمل الإقفالات حتى آخر يوم وأقفل الرصيد على صفر قبل الإيقاف.", "service_retirement_requires_zero_close");

    private static readonly Expression<Func<ServiceCompany, ServiceCompanyDetails>> CompanyProjection =
        row => new ServiceCompanyDetails(row.Id, row.BranchId, row.Name, row.DisabledAtUtc, row.RowVersion);
    private static readonly Expression<Func<ServiceMachine, ServiceMachineDetails>> MachineProjection =
        row => new ServiceMachineDetails(row.Id, row.BranchId, row.ProviderId, row.Code, row.DisplayName,
            row.StartDate, row.InitialBalance, row.RetiredOn, row.RowVersion);

    public async Task<Result<PagedResult<ServiceCompanyDetails>>> ListCompaniesAsync(ServiceCompanyQuery query, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(query.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<PagedResult<ServiceCompanyDetails>>.Failure(branch.Error);
        }

        var rows = db.ServiceProviders.AsNoTracking().Where(row => row.BranchId == branch.Value
            && (query.IncludeInactive || row.DisabledAtUtc == null));
        var page = await ReadPageAsync(rows.OrderBy(row => row.NormalizedName).ThenBy(row => row.Id)
            .Select(CompanyProjection), query, token);
        return Result<PagedResult<ServiceCompanyDetails>>.Success(page);
    }

    public async Task<Result<ServiceCompanyDetails>> GetCompanyAsync(long id, CancellationToken token)
    {
        var row = await db.ServiceProviders.AsNoTracking().Where(company => company.Id == id)
            .Select(CompanyProjection).SingleOrDefaultAsync(token);
        return row is null ? Result<ServiceCompanyDetails>.Failure(CompanyMissing) : Result<ServiceCompanyDetails>.Success(row);
    }

    public async Task<Result<PagedResult<ServiceMachineDetails>>> ListMachinesAsync(long companyId, ServiceDirectoryQuery query,
        CancellationToken token)
    {
        if (!await db.ServiceProviders.AnyAsync(row => row.Id == companyId, token))
        {
            return Result<PagedResult<ServiceMachineDetails>>.Failure(CompanyMissing);
        }

        var rows = db.ServiceMachines.AsNoTracking().Where(row => row.ProviderId == companyId
            && (query.IncludeInactive || row.RetiredOn == null));
        var page = await ReadPageAsync(rows.OrderBy(row => row.NormalizedCode).ThenBy(row => row.Id)
            .Select(MachineProjection), query, token);
        return Result<PagedResult<ServiceMachineDetails>>.Success(page);
    }

    public async Task<Result<ServiceMachineDetails>> GetMachineAsync(long id, CancellationToken token)
    {
        var row = await db.ServiceMachines.AsNoTracking().Where(machine => machine.Id == id)
            .Select(MachineProjection).SingleOrDefaultAsync(token);
        return row is null ? Result<ServiceMachineDetails>.Failure(MachineMissing) : Result<ServiceMachineDetails>.Success(row);
    }

    public async Task<Result<ServiceCompanyDetails>> CreateCompanyAsync(CreateServiceCompanyRequest request, CancellationToken token)
    {
        if (!ValidText(request.Name, 160)) return Result<ServiceCompanyDetails>.Failure(InvalidText);
        if (user.UserId is not { } actor) return Result<ServiceCompanyDetails>.Failure(MissingActor);
        var branch = await branches.ResolveAsync(request.BranchId, token);
        if (branch.IsFailure) return Result<ServiceCompanyDetails>.Failure(branch.Error);

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var company = new ServiceCompany
        {
            BranchId = branch.Value, Name = request.Name.Trim(), NormalizedName = Normalize(request.Name),
            CreatedById = actor, CreatedAtUtc = clock.UtcNow,
        };
        db.ServiceProviders.Add(company);
        var error = await SaveAsync(DuplicateName, token);
        if (error is not null) return Result<ServiceCompanyDetails>.Failure(error);
        Record(ActivityActions.ServiceCompanyCreated, nameof(ServiceCompany), company.Id, company.BranchId,
            null, new { company.Name });
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<ServiceCompanyDetails>.Success(Details(company));
    }

    public Task<Result<ServiceCompanyDetails>> RenameCompanyAsync(long id, RenameServiceDirectoryRequest request, CancellationToken token) =>
        ChangeCompanyAsync(id, request, ActivityActions.ServiceCompanyUpdated, (company, _) =>
        {
            if (!ValidText(request.Name, 160)) return Task.FromResult<Error?>(InvalidText);
            company.Name = request.Name.Trim();
            company.NormalizedName = Normalize(request.Name);
            return Task.FromResult<Error?>(null);
        }, null, token);

    public Task<Result<ServiceCompanyDetails>> DisableCompanyAsync(long id, StopServiceDirectoryRequest request, CancellationToken token) =>
        ChangeCompanyAsync(id, request, ActivityActions.ServiceCompanyDisabled, async (company, actor) =>
        {
            if (!ValidText(request.Reason, 300)) return InvalidText;
            if (await db.ServiceMachines.AnyAsync(row => row.BranchId == company.BranchId
                    && row.ProviderId == company.Id && row.RetiredOn == null, token))
            {
                return Error.Conflict("أوقف الماكينات العاملة قبل إيقاف الشركة.", "service_company_has_active_machines");
            }

            company.DisabledAtUtc = clock.UtcNow;
            company.DisabledById = actor;
            company.DisableReason = request.Reason.Trim();
            return null;
        }, request.Reason, token);

    public async Task<Result<ServiceMachineDetails>> RegisterMachineAsync(long companyId, RegisterServiceMachineRequest request,
        CancellationToken token)
    {
        if (!ValidText(request.Code, 64) || !ValidText(request.DisplayName, 160))
            return Result<ServiceMachineDetails>.Failure(InvalidText);
        if (!ValidBalance(request.InitialBalance)) return Result<ServiceMachineDetails>.Failure(InvalidBalance);
        if (user.UserId is not { } actor) return Result<ServiceMachineDetails>.Failure(MissingActor);
        var branchId = await CompanyBranchAsync(companyId, token);
        if (branchId is null) return Result<ServiceMachineDetails>.Failure(CompanyMissing);

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await locks.CompanyAsync(branchId.Value, companyId, exclusive: false, token);
        var company = await FindCompanyAsync(companyId, branchId.Value, token);
        if (company is null) return Result<ServiceMachineDetails>.Failure(CompanyMissing);
        if (company.DisabledAtUtc is not null) return Result<ServiceMachineDetails>.Failure(CompanyStopped);

        var calendar = await calendars.GetAsync(token);
        var now = clock.UtcNow;
        var machine = new ServiceMachine
        {
            BranchId = company.BranchId, ProviderId = company.Id, Code = request.Code.Trim(),
            NormalizedCode = Normalize(request.Code), DisplayName = request.DisplayName.Trim(),
            StartDate = calendar.GetBusinessDate(now), InitialBalance = request.InitialBalance!.Value,
            CreatedAtUtc = now, CreatedById = actor, LastActivityAtUtc = now,
        };
        db.ServiceMachines.Add(machine);
        var error = await SaveAsync(DuplicateCode, token);
        if (error is not null) return Result<ServiceMachineDetails>.Failure(error);
        Record(ActivityActions.ServiceMachineRegistered, nameof(ServiceMachine), machine.Id, machine.BranchId,
            null, new { machine.ProviderId, machine.Code, machine.DisplayName, machine.StartDate, machine.InitialBalance });
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<ServiceMachineDetails>.Success(Details(machine));
    }

    public Task<Result<ServiceMachineDetails>> RenameMachineAsync(long id, RenameServiceDirectoryRequest request, CancellationToken token) =>
        ChangeMachineAsync(id, request, ActivityActions.ServiceMachineUpdated, (machine, _) =>
        {
            if (!ValidText(request.Name, 160)) return Task.FromResult<Error?>(InvalidText);
            machine.DisplayName = request.Name.Trim();
            return Task.FromResult<Error?>(null);
        }, null, token);

    public Task<Result<ServiceMachineDetails>> CorrectOpeningAsync(long id, CorrectServiceOpeningRequest request, CancellationToken token) =>
        ChangeMachineAsync(id, request, ActivityActions.ServiceMachineOpeningCorrected, async (machine, _) =>
        {
            if (!ValidText(request.Reason, 300)) return InvalidText;
            if (!ValidBalance(request.InitialBalance)) return InvalidBalance;
            if (await MachineOperations(machine).AnyAsync(token))
                return Error.Conflict("بدأت حركة الماكينة بالفعل.", "service_machine_opening_locked");
            if (machine.InitialBalance == request.InitialBalance)
                return Error.Validation("أدخل رصيد افتتاح مختلفًا.");
            machine.InitialBalance = request.InitialBalance!.Value;
            return null;
        }, request.Reason, token);

    public Task<Result<ServiceMachineDetails>> RetireMachineAsync(long id, RetireServiceMachineRequest request, CancellationToken token) =>
        ChangeMachineAsync(id, request, ActivityActions.ServiceMachineRetired, async (machine, actor) =>
        {
            if (!ValidText(request.Reason, 300)) return InvalidText;
            var calendar = await calendars.GetAsync(token);
            if (request.RetiredOn is not { } date || date < machine.StartDate || date > calendar.Today)
                return Error.Validation("تاريخ الإيقاف خارج نطاق تشغيل الماكينة.");

            // The machine lock serializes retirement against all writes to its service history.
            var closures = db.ServiceDayClosures.AsNoTracking()
                .Where(row => row.BranchId == machine.BranchId && row.MachineId == machine.Id);
            var lastBalance = await closures.Where(row => row.BusinessDate == date)
                .OrderByDescending(row => row.Revision).Select(row => (decimal?)row.ClosingBalance).FirstOrDefaultAsync(token);
            var closedDays = await closures.Where(row => row.BusinessDate >= machine.StartDate && row.BusinessDate <= date)
                .Select(row => row.BusinessDate).Distinct().CountAsync(token);
            if (lastBalance != 0m || closedDays != date.DayNumber - machine.StartDate.DayNumber + 1
                || await MachineOperations(machine).AnyAsync(row => row.BusinessDate > date, token)
                || await closures.AnyAsync(row => row.BusinessDate > date, token))
                return MissingRetirementClose;

            machine.RetiredOn = date;
            machine.RetiredById = actor;
            machine.RetiredAtUtc = clock.UtcNow;
            machine.RetireReason = request.Reason.Trim();
            return null;
        }, request.Reason, token);

    private async Task<Result<ServiceCompanyDetails>> ChangeCompanyAsync(long id, ServiceDirectoryVersion request, string action,
        Func<ServiceCompany, int, Task<Error?>> change, string? reason, CancellationToken token)
    {
        if (user.UserId is not { } actor) return Result<ServiceCompanyDetails>.Failure(MissingActor);
        var branch = await CompanyBranchAsync(id, token);
        if (branch is null) return Result<ServiceCompanyDetails>.Failure(CompanyMissing);

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await locks.CompanyAsync(branch.Value, id, exclusive: true, token);
        var company = await FindCompanyAsync(id, branch.Value, token);
        if (company is null) return Result<ServiceCompanyDetails>.Failure(CompanyMissing);
        if (!company.RowVersion.AsSpan().SequenceEqual(request.RowVersion)) return Result<ServiceCompanyDetails>.Failure(Stale);
        if (company.DisabledAtUtc is not null) return Result<ServiceCompanyDetails>.Failure(CompanyStopped);

        var before = new { company.Name, company.DisabledAtUtc };
        var error = await change(company, actor);
        if (error is not null) return Result<ServiceCompanyDetails>.Failure(error);
        var after = new { company.Name, company.DisabledAtUtc };
        if (!before.Equals(after))
        {
            Record(action, nameof(ServiceCompany), id, company.BranchId, before, after, reason);
            error = await SaveAsync(DuplicateName, token);
            if (error is not null) return Result<ServiceCompanyDetails>.Failure(error);
        }

        await transaction.CommitAsync(token);
        return Result<ServiceCompanyDetails>.Success(Details(company));
    }

    private async Task<Result<ServiceMachineDetails>> ChangeMachineAsync(long id, ServiceDirectoryVersion request, string action,
        Func<ServiceMachine, int, Task<Error?>> change, string? reason, CancellationToken token)
    {
        if (user.UserId is not { } actor) return Result<ServiceMachineDetails>.Failure(MissingActor);
        var key = await db.ServiceMachines.AsNoTracking().Where(row => row.Id == id)
            .Select(row => new { row.BranchId, row.ProviderId }).SingleOrDefaultAsync(token);
        if (key is null) return Result<ServiceMachineDetails>.Failure(MachineMissing);

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await locks.CompanyAsync(key.BranchId, key.ProviderId, exclusive: false, token);
        await locks.MachineAsync(key.BranchId, id, token);
        var company = await FindCompanyAsync(key.ProviderId, key.BranchId, token);
        var machine = await db.ServiceMachines.SingleOrDefaultAsync(row => row.Id == id && row.BranchId == key.BranchId, token);
        if (company is null || machine is null) return Result<ServiceMachineDetails>.Failure(MachineMissing);
        if (!machine.RowVersion.AsSpan().SequenceEqual(request.RowVersion)) return Result<ServiceMachineDetails>.Failure(Stale);
        if (machine.RetiredOn is not null || company.DisabledAtUtc is not null)
            return Result<ServiceMachineDetails>.Failure(MachineStopped);

        var before = new { machine.DisplayName, machine.InitialBalance, machine.RetiredOn };
        var error = await change(machine, actor);
        if (error is not null) return Result<ServiceMachineDetails>.Failure(error);
        var after = new { machine.DisplayName, machine.InitialBalance, machine.RetiredOn };
        if (!before.Equals(after))
        {
            machine.LastActivityAtUtc = clock.UtcNow;
            Record(action, nameof(ServiceMachine), id, machine.BranchId, before, after, reason);
            error = await SaveAsync(DuplicateCode, token);
            if (error is not null) return Result<ServiceMachineDetails>.Failure(error);
        }

        await transaction.CommitAsync(token);
        return Result<ServiceMachineDetails>.Success(Details(machine));
    }

    private Task<int?> CompanyBranchAsync(long id, CancellationToken token) => db.ServiceProviders.AsNoTracking()
        .Where(row => row.Id == id).Select(row => (int?)row.BranchId).SingleOrDefaultAsync(token);

    private Task<ServiceCompany?> FindCompanyAsync(long id, int branch, CancellationToken token) =>
        db.ServiceProviders.SingleOrDefaultAsync(row => row.Id == id && row.BranchId == branch, token);

    private IQueryable<ServiceOperation> MachineOperations(ServiceMachine machine) =>
        db.ServiceOperations.Where(row => row.BranchId == machine.BranchId && row.MachineId == machine.Id);

    private async Task<Error?> SaveAsync(Error duplicate, CancellationToken token)
    {
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Stale; }
        catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue) { return duplicate; }
        return null;
    }

    private void Record(string action, string entity, long id, int branch, object? before, object after, string? reason = null) =>
        activity.Add(new ActivityEntry(action, entity, id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(user.UserId, branch), OldValues = before, NewValues = after, Reason = reason?.Trim(),
        });

    private static async Task<PagedResult<T>> ReadPageAsync<T>(IQueryable<T> rows, ServiceDirectoryQuery query, CancellationToken token) =>
        new(await rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(token),
            query.Page, query.PageSize, await rows.CountAsync(token));

    private static bool ValidText(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;
    private static string Normalize(string value) => value.Trim().ToUpperInvariant();
    private static bool ValidBalance(decimal? value) => value is >= 0m and <= 9_999_999_999_999_999.99m
        && value == Money.Round2(value.Value);
    private static ServiceCompanyDetails Details(ServiceCompany row) =>
        new(row.Id, row.BranchId, row.Name, row.DisabledAtUtc, row.RowVersion);
    private static ServiceMachineDetails Details(ServiceMachine row) =>
        new(row.Id, row.BranchId, row.ProviderId, row.Code, row.DisplayName, row.StartDate, row.InitialBalance, row.RetiredOn, row.RowVersion);
}
