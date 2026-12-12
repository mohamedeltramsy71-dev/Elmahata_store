using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;

namespace Elmahata.Application.Sales;

internal sealed record SaleReportScope(int? BranchId, UtcRange Range)
{
    public static async Task<Result<SaleReportScope>> ResolveAsync(
        SalePeriodQuery query, IBusinessCalendar calendar, ICurrentUser user, StockBranchResolver branches,
        CancellationToken cancellationToken)
    {
        var from = query.From ?? query.To ?? calendar.Today;
        var to = query.To ?? from;
        if (from > to || from.Year < 2 || to.Year > 9998)
        {
            return Result<SaleReportScope>.Failure(Error.Validation("فترة التقرير غير صحيحة."));
        }

        int? branchId = null;
        if (!user.HasAllBranchAccess || query.BranchId.HasValue)
        {
            var branch = await branches.ResolveAsync(query.BranchId, cancellationToken);
            if (branch.IsFailure)
            {
                return Result<SaleReportScope>.Failure(branch.Error);
            }

            branchId = branch.Value;
        }

        return Result<SaleReportScope>.Success(new SaleReportScope(
            branchId, new UtcRange(calendar.GetDayRange(from).StartUtc, calendar.GetDayRange(to).EndUtc)));
    }
}
