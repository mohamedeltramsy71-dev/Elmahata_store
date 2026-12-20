using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

public sealed class ServiceProviderRowLocks(AppDbContext context) : IServiceProviderRowLocks
{
    public Task CompanyAsync(int branchId, long companyId, bool exclusive, CancellationToken cancellationToken)
    {
        RequireTransaction(branchId, companyId);
        if (exclusive)
        {
            return context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [dbo].[ServiceProviders] WITH (XLOCK, HOLDLOCK, INDEX([PK_ServiceProviders])) WHERE [Id] = {companyId} AND [BranchId] = {branchId}",
                cancellationToken);
        }
        return context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[ServiceProviders] WITH (HOLDLOCK, INDEX([PK_ServiceProviders])) WHERE [Id] = {companyId} AND [BranchId] = {branchId}",
            cancellationToken);
    }

    public Task MachineAsync(int branchId, long machineId, CancellationToken cancellationToken)
    {
        RequireTransaction(branchId, machineId);
        return context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM [dbo].[ServiceMachines] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {machineId} AND [BranchId] = {branchId}",
            cancellationToken);
    }

    public Task TopUpAsync(int branchId, long machineId, DateOnly date, long topUpId, CancellationToken cancellationToken)
    {
        RequireTransaction(branchId, machineId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(topUpId);
        return context.Database.ExecuteSqlAsync(
            $"""
            SELECT 1 FROM [dbo].[ServiceTopUps] WITH (UPDLOCK, HOLDLOCK)
            WHERE [Id] = {topUpId} AND [BranchId] = {branchId} AND [MachineId] = {machineId} AND [BusinessDate] = {date}
            """, cancellationToken);
    }

    public async Task ClosuresAsync(int branchId, long machineId, IEnumerable<DateOnly> dates, CancellationToken cancellationToken)
    {
        RequireTransaction(branchId, machineId);
        ArgumentNullException.ThrowIfNull(dates);
        foreach (var date in dates.Distinct().Order())
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                SELECT 1 FROM [dbo].[ServiceDayClosures] WITH (UPDLOCK, HOLDLOCK,
                    INDEX([IX_ServiceDayClosures_BranchId_MachineId_BusinessDate_Revision]), FORCESEEK)
                WHERE [BranchId] = {branchId} AND [MachineId] = {machineId} AND [BusinessDate] = {date}
                """, cancellationToken);
        }
    }

    private void RequireTransaction(int branchId, long id)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Service provider locks require an active transaction.");
        }
    }
}
