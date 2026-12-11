using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Payments;

/// <summary>Reading payment methods.</summary>
public sealed class PaymentMethodReader
{
    private readonly IAppDbContext _context;

    public PaymentMethodReader(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<PaymentMethodDetails>> ListAsync(
        bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var query = _context.PaymentMethods.AsNoTracking();

        if (!includeInactive)
        {
            query = query.Where(method => method.IsActive);
        }

        return await query
            .OrderBy(method => method.DisplayOrder)
            .ThenBy(method => method.Id)
            .Select(method => new PaymentMethodDetails(
                method.Id,
                method.Name,
                method.Kind,
                method.IsSystem,
                method.IsActive,
                method.DisplayOrder))
            .ToListAsync(cancellationToken);
    }
}
