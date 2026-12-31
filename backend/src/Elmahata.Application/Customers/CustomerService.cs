using System.Linq.Expressions;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Customers;

public sealed class CustomerService
{
    private static readonly Error InvalidPhone = Error.Validation("أدخل رقم هاتف مصري صالحًا.", "customer_phone_invalid");
    private static readonly Error NotFound = Error.NotFound("العميل غير موجود.");
    private static readonly Error Inactive = Error.Conflict("حساب العميل غير نشط.", "customer_inactive");

    private static readonly Expression<Func<Customer, CustomerItem>> ToItem = customer =>
        new CustomerItem(customer.Id, customer.FullName, customer.Phone, customer.IsActive);

    private readonly IAppDbContext _context;
    private readonly ISaveConflictDetector _conflicts;
    private readonly StockBranchResolver _branches;

    public CustomerService(IAppDbContext context, ISaveConflictDetector conflicts, StockBranchResolver branches)
    {
        _context = context;
        _conflicts = conflicts;
        _branches = branches;
    }

    public async Task<Result<CustomerCreation>> CreateAsync(CreateCustomerRequest request, CancellationToken cancellationToken)
    {
        string name = request.FullName.Trim();
        string searchName = SearchNormalizer.Normalize(name);
        if (name.Length > 200 || searchName.Length == 0)
        {
            return Result<CustomerCreation>.Failure(Error.Validation("أدخل اسم العميل."));
        }

        if (!EgyptianPhone.TryNormalize(request.Phone, out var phone))
        {
            return Result<CustomerCreation>.Failure(InvalidPhone);
        }

        if (!await _context.TryLockCustomerPhoneForCreationAsync(phone, cancellationToken))
        {
            return Result<CustomerCreation>.Failure(Error.Conflict(
                "تعذر إتمام العملية بسبب تعارض مؤقت. حاول مرة أخرى.", ErrorCodes.LockConflict));
        }

        var existing = await ByPhoneAsync(phone, cancellationToken);
        if (existing is not null)
        {
            return Existing(existing);
        }

        var customer = new Customer
        {
            FullName = name,
            SearchName = searchName,
            Phone = request.Phone.Trim(),
            NormalizedPhone = phone,
        };

        _context.Customers.Add(customer);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (_conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            // The unique index settles concurrent requests for the same normalized phone.
            _context.Customers.Entry(customer).State = EntityState.Detached;
            existing = await ByPhoneAsync(phone, cancellationToken);
            if (existing is null)
            {
                throw;
            }

            return Existing(existing);
        }

        return Result<CustomerCreation>.Success(new(new CustomerItem(customer.Id, name, customer.Phone, true), true));
    }

    public async Task<Result<PagedResult<CustomerItem>>> ListAsync(CustomerListQuery request, CancellationToken cancellationToken)
    {
        var customers = _context.Customers.AsNoTracking().Where(customer => customer.IsActive);
        if (!string.IsNullOrWhiteSpace(request.Phone))
        {
            if (!EgyptianPhone.TryNormalize(request.Phone, out var phone))
            {
                return Result<PagedResult<CustomerItem>>.Failure(InvalidPhone);
            }

            customers = customers.Where(customer => customer.NormalizedPhone == phone);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            if (EgyptianPhone.TryNormalize(request.Search, out var phone))
            {
                customers = customers.Where(customer => customer.NormalizedPhone == phone);
            }
            else
            {
                foreach (string word in SearchNormalizer.Normalize(request.Search).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    customers = customers.Where(customer => customer.SearchName.Contains(word));
                }
            }
        }

        int count = await customers.CountAsync(cancellationToken);
        var items = await customers.OrderBy(customer => customer.SearchName).ThenBy(customer => customer.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(ToItem).ToListAsync(cancellationToken);

        return Result<PagedResult<CustomerItem>>.Success(new(items, request.Page, request.PageSize, count));
    }

    public async Task<Result<CustomerDetails>> GetAsync(int id, int? branchId, CancellationToken cancellationToken)
    {
        if (branchId.HasValue)
        {
            var branch = await _branches.ResolveAsync(branchId, cancellationToken);
            if (branch.IsFailure)
            {
                return Result<CustomerDetails>.Failure(branch.Error);
            }
        }

        var customer = await _context.Customers.AsNoTracking().Where(row => row.Id == id)
            .Select(ToItem).SingleOrDefaultAsync(cancellationToken);
        if (customer is null)
        {
            return Result<CustomerDetails>.Failure(NotFound);
        }

        var sales = await Invoices(id, branchId).Where(invoice => invoice.Status == SaleInvoiceStatus.Posted)
            .GroupBy(invoice => invoice.CustomerId)
            .Select(group => new { Count = group.Count(), Total = group.Sum(invoice => invoice.Total) })
            .SingleOrDefaultAsync(cancellationToken);
        decimal returns = await _context.SaleReturns.AsNoTracking()
            .Where(item => item.CustomerId == id && (branchId == null || item.BranchId == branchId))
            .SumAsync(item => item.TotalCredit, cancellationToken);
        var payments = await _context.CustomerPayments.AsNoTracking()
            .Where(item => item.CustomerId == id && (branchId == null || item.BranchId == branchId))
            .GroupBy(item => item.Direction)
            .Select(group => new { Direction = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(group => group.Direction, group => group.Amount, cancellationToken);
        decimal balance = await _context.CustomerBranchBalances.AsNoTracking()
            .Where(item => item.CustomerId == id && (branchId == null || item.BranchId == branchId))
            .SumAsync(item => item.Balance, cancellationToken);

        return Result<CustomerDetails>.Success(new(
            customer, sales?.Count ?? 0, sales?.Total ?? 0m,
            payments.GetValueOrDefault(CustomerPaymentDirection.Receipt),
            payments.GetValueOrDefault(CustomerPaymentDirection.Refund),
            returns, balance));
    }

    public async Task<Result<PagedResult<CustomerInvoiceItem>>> ListInvoicesAsync(
        int id, CustomerInvoicesQuery request, CancellationToken cancellationToken)
    {
        if (request.BranchId.HasValue)
        {
            var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);
            if (branch.IsFailure)
            {
                return Result<PagedResult<CustomerInvoiceItem>>.Failure(branch.Error);
            }
        }

        if (!await _context.Customers.AnyAsync(customer => customer.Id == id, cancellationToken))
        {
            return Result<PagedResult<CustomerInvoiceItem>>.Failure(NotFound);
        }

        var invoices = Invoices(id, request.BranchId);
        int count = await invoices.CountAsync(cancellationToken);
        var items = await invoices.OrderByDescending(invoice => invoice.PostedAtUtc).ThenByDescending(invoice => invoice.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(invoice => new CustomerInvoiceItem(
                invoice.Id, invoice.BranchId, invoice.Number, invoice.PostedAtUtc,
                invoice.Total, invoice.PaidAtPosting, invoice.DueAtPosting, invoice.Status))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<CustomerInvoiceItem>>.Success(new(items, request.Page, request.PageSize, count));
    }

    private IQueryable<SaleInvoice> Invoices(int id, int? branchId) =>
        _context.SaleInvoices.AsNoTracking().Where(invoice =>
            invoice.CustomerId == id && (branchId == null || invoice.BranchId == branchId));

    private Task<CustomerItem?> ByPhoneAsync(string phone, CancellationToken cancellationToken) =>
        _context.CustomersForCreation(phone).AsNoTracking()
            .Select(ToItem).SingleOrDefaultAsync(cancellationToken);

    private static Result<CustomerCreation> Existing(CustomerItem customer) => customer.IsActive
        ? Result<CustomerCreation>.Success(new(customer, false))
        : Result<CustomerCreation>.Failure(Inactive);
}
