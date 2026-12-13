using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

public sealed class PromotionBenefitLock : IPromotionBenefitLock
{
    private readonly AppDbContext _context;

    public PromotionBenefitLock(AppDbContext context) => _context = context;

    public async Task AcquireWebDocumentAsync(long documentId, int branchId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        await _context.Database.ExecuteSqlAsync($"""
            SELECT [Id] FROM [dbo].[PriceDocuments] WITH (UPDLOCK, HOLDLOCK)
            WHERE [Id] = {documentId} AND [BranchId] = {branchId} AND [Channel] = 2
            """, cancellationToken);
    }

    public async Task AcquireAsync(int? branchId, IEnumerable<long> promotionIds, IEnumerable<long> couponIds,
        IEnumerable<long> useIds, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        if (branchId is <= 0) throw new ArgumentOutOfRangeException(nameof(branchId));
        foreach (long id in promotionIds.Distinct().Order())
        {
            await _context.Database.ExecuteSqlAsync($"""
                SELECT [Id] FROM [dbo].[Promotions] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Id] = {id} AND ([BranchId] IS NULL OR [BranchId] = {branchId})
                """, cancellationToken);
        }

        foreach (long id in couponIds.Distinct().Order())
        {
            await _context.Database.ExecuteSqlAsync(
                $"SELECT [Id] FROM [dbo].[Coupons] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}", cancellationToken);
        }

        foreach (long id in useIds.Distinct().Order())
        {
            await _context.Database.ExecuteSqlAsync($"""
                SELECT benefit.[Id] FROM [dbo].[BenefitUses] AS benefit WITH (UPDLOCK, HOLDLOCK)
                WHERE benefit.[Id] = {id} AND EXISTS (
                    SELECT 1 FROM [dbo].[PriceDocuments] AS document
                    WHERE document.[Id] = benefit.[PriceDocumentId] AND document.[BranchId] = {branchId})
                """, cancellationToken);
        }
    }

    private void RequireTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Promotion benefit locks require an active transaction.");
    }
}
