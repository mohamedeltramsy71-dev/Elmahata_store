using Elmahata.Application.Abstractions;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Promotions;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class PromotionSchemaTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Web_document_is_branch_scoped_and_order_key_cannot_be_reused()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var first = new Branch { Name = "First promotion branch" };
        var second = new Branch { Name = "Second promotion branch" };
        db.Branches.AddRange(first, second);
        await db.SaveChangesAsync(token);
        var key = Guid.NewGuid();
        db.PriceDocuments.Add(Document(first.Id, key));
        await db.SaveChangesAsync(token);
        db.ChangeTracker.Clear();

        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = second.Id;
        (await db.PriceDocuments.AnyAsync(token)).ShouldBeFalse();
        db.PriceDocuments.Add(Document(second.Id, key));
        var error = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        error.InnerException.ShouldBeOfType<SqlException>().Number.ShouldBeOneOf(2601, 2627);
        db.ChangeTracker.Clear();

        Factory.CurrentUser.BranchId = first.Id;
        (await db.PriceDocuments.SingleAsync(token)).WebOrderKey.ShouldBe((Guid?)key);
    }

    [Fact]
    public async Task Benefit_locks_require_a_transaction_and_accept_duplicate_campaign_and_coupon_ids()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var locks = scope.ServiceProvider.GetRequiredService<IPromotionBenefitLock>();
        await Should.ThrowAsync<InvalidOperationException>(() => locks.AcquireAsync(1, [], [], [], token));

        var branch = new Branch { Name = "Promotion lock branch" };
        var promotion = new Promotion { Channel = PromotionChannel.Web, Kind = PromotionKind.Product };
        var coupon = new Coupon { NormalizedCode = "LOCK-TEST" };
        db.AddRange(branch, promotion, coupon);
        await db.SaveChangesAsync(token);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.AcquireAsync(branch.Id, [promotion.Id, promotion.Id], [coupon.Id, coupon.Id], [], token);
        await tx.RollbackAsync(token);
    }

    private PriceDocument Document(int branchId, Guid orderKey) => new()
    {
        Channel = PromotionChannel.Web, BranchId = branchId, WebOrderKey = orderKey, PricedAtUtc = Factory.Clock.UtcNow,
        QuoteFingerprint = new string('A', 64), GoodsGross = 100m, GoodsNet = 90m, DeliveryFee = 15m, Total = 105m,
    };
}
