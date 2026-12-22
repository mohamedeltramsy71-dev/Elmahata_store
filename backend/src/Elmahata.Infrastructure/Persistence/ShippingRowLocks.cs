using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

public sealed class ShippingRowLocks(AppDbContext context) : IShippingRowLocks
{
    public async Task RatesAsync(int companyId, int governorateId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(companyId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(governorateId);

        // Use the unfiltered version index so a previously unused pair is range-locked too.
        await context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM [dbo].[ShippingRates] WITH (UPDLOCK, HOLDLOCK, INDEX([IX_ShippingRates_CompanyId_GovernorateId_EffectiveFromUtc]), FORCESEEK)
            WHERE [CompanyId] = {companyId} AND [GovernorateId] = {governorateId}
            """, cancellationToken);
    }

    public async Task DirectoryAsync(int companyId, int governorateId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(companyId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(governorateId);
        // Keep activation and address labels stable between the price check and the invoice insert.
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[ShippingCompanies] WITH (HOLDLOCK, INDEX([PK_ShippingCompanies])) WHERE [Id] = {companyId}", cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[Governorates] WITH (HOLDLOCK, INDEX([PK_Governorates])) WHERE [Id] = {governorateId}", cancellationToken);
    }

    public async Task OrdersAsync(int branchId, IEnumerable<long> orderIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        foreach (var id in OrderedIds(branchId, orderIds))
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [dbo].[ShippingOrders] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id} AND [BranchId] = {branchId}",
                cancellationToken);
        }
    }

    public async Task WebOrdersAsync(int branchId, IEnumerable<long> orderIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        foreach (var id in OrderedIds(branchId, orderIds))
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [dbo].[WebOrders] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id} AND [BranchId] = {branchId}",
                cancellationToken);
        }
    }

    public async Task SettlementsAsync(int branchId, IEnumerable<long> settlementIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        foreach (var id in OrderedIds(branchId, settlementIds))
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [dbo].[CarrierSettlements] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id} AND [BranchId] = {branchId}",
                cancellationToken);
        }
    }

    public async Task CarrierBalanceAsync(int companyId, int branchId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(companyId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);

        await context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM [dbo].[CarrierBranchBalances] WITH (UPDLOCK, HOLDLOCK, INDEX([PK_CarrierBranchBalances]), FORCESEEK)
            WHERE [CompanyId] = {companyId} AND [BranchId] = {branchId}
            """, cancellationToken);
    }

    private static long[] OrderedIds(int branchId, IEnumerable<long> ids)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        ArgumentNullException.ThrowIfNull(ids);
        var ordered = ids.Distinct().Order().ToArray();
        if (ordered.Length != 0 && ordered[0] <= 0)
        {
            throw new ArgumentException("Expected positive document IDs.", nameof(ids));
        }

        return ordered;
    }

    private void RequireTransaction()
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Shipping locks require an active transaction.");
        }
    }
}
