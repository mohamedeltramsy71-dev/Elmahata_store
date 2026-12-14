using System.Globalization;
using System.Linq.Expressions;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class ShippingDirectory(IAppDbContext db, IActivityLogger activity, ISaveConflictDetector conflicts)
{
    private static readonly Error NotFound = Error.NotFound("شركة الشحن غير موجودة.", "shipping_company_not_found");
    private static readonly Error NameTaken = Error.Conflict("اسم شركة الشحن مستخدم بالفعل.", "shipping_company_name_taken");
    private static readonly Error StaleVersion = Error.Conflict("تم تعديل شركة الشحن. حدّث البيانات قبل الحفظ.", "shipping_company_changed");

    private static readonly Expression<Func<ShippingCompany, ShippingCompanyDetails>> ProjectCompany =
        row => new ShippingCompanyDetails(row.Id, row.Name, row.Phone, row.ContactName, row.IsActive, row.RowVersion);

    public async Task<PagedResult<ShippingCompanyDetails>> ListCompaniesAsync(ShippingCompanyListQuery query, CancellationToken token)
    {
        var companies = db.ShippingCompanies.AsNoTracking();
        if (!query.IncludeInactive)
        {
            companies = companies.Where(row => row.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();
            companies = companies.Where(row => row.NormalizedName.Contains(search));
        }

        var count = await companies.CountAsync(token);
        var items = await companies.OrderBy(row => row.NormalizedName).ThenBy(row => row.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(ProjectCompany).ToListAsync(token);
        return new PagedResult<ShippingCompanyDetails>(items, query.Page, query.PageSize, count);
    }

    public async Task<Result<ShippingCompanyDetails>> GetCompanyAsync(int id, CancellationToken token)
    {
        var result = await db.ShippingCompanies.AsNoTracking().Where(row => row.Id == id)
            .Select(ProjectCompany).SingleOrDefaultAsync(token);
        return result is null ? Result<ShippingCompanyDetails>.Failure(NotFound) : Result<ShippingCompanyDetails>.Success(result);
    }

    public async Task<IReadOnlyList<GovernorateDetails>> ListGovernoratesAsync(bool includeInactive, CancellationToken token) =>
        await db.Governorates.AsNoTracking().Where(row => includeInactive || row.IsActive)
            .OrderBy(row => row.NameAr).ThenBy(row => row.Code)
            .Select(row => new GovernorateDetails(row.Id, row.Code, row.NameAr, row.IsActive)).ToListAsync(token);

    public async Task<Result<ShippingCompanyDetails>> CreateAsync(CreateShippingCompanyRequest request, CancellationToken token)
    {
        var company = new ShippingCompany();
        SetContactDetails(company, request);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        try
        {
            db.ShippingCompanies.Add(company);
            await db.SaveChangesAsync(token);
            Record(ActivityActions.ShippingCompanyCreated, company, before: null);
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
        }
        catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            return Result<ShippingCompanyDetails>.Failure(NameTaken);
        }

        return Result<ShippingCompanyDetails>.Success(Details(company));
    }

    public async Task<Result<ShippingCompanyDetails>> UpdateAsync(int id, UpdateShippingCompanyRequest request, CancellationToken token)
    {
        var company = await db.ShippingCompanies.SingleOrDefaultAsync(row => row.Id == id, token);
        if (company is null)
        {
            return Result<ShippingCompanyDetails>.Failure(NotFound);
        }

        if (!company.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result<ShippingCompanyDetails>.Failure(StaleVersion);
        }

        var before = Details(company);
        SetContactDetails(company, request);
        company.IsActive = request.IsActive ?? company.IsActive;
        if (before == Details(company))
        {
            return Result<ShippingCompanyDetails>.Success(before);
        }

        Record(ActivityActions.ShippingCompanyUpdated, company, before);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ShippingCompanyDetails>.Failure(StaleVersion);
        }
        catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            return Result<ShippingCompanyDetails>.Failure(NameTaken);
        }

        return Result<ShippingCompanyDetails>.Success(Details(company));
    }

    private static void SetContactDetails(ShippingCompany company, CreateShippingCompanyRequest request)
    {
        company.Name = request.Name.Trim();
        company.NormalizedName = company.Name.ToUpperInvariant();
        company.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        company.ContactName = string.IsNullOrWhiteSpace(request.ContactName) ? null : request.ContactName.Trim();
    }

    private static ShippingCompanyDetails Details(ShippingCompany company) =>
        new(company.Id, company.Name, company.Phone, company.ContactName, company.IsActive, company.RowVersion);

    private void Record(string action, ShippingCompany company, ShippingCompanyDetails? before)
    {
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.ShippingCompany, company.Id.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = before is null ? null : new { before.Name, before.IsActive },
            NewValues = new
            {
                company.Name,
                company.IsActive,
                ContactChanged = before?.Phone != company.Phone || before?.ContactName != company.ContactName,
            },
        });
    }
}
