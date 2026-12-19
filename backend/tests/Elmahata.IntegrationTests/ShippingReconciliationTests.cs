using Elmahata.Domain.Branches;
using Elmahata.Domain.Shipping;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ShippingReconciliationTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task The_review_detects_an_unsupported_carrier_balance()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Shipping review" };
        var company = new ShippingCompany { Name = "Carrier", NormalizedName = "CARRIER" };
        db.AddRange(branch, company);
        await db.SaveChangesAsync(token);
        db.CarrierBranchBalances.Add(new CarrierBranchBalance
        {
            BranchId = branch.Id,
            CompanyId = company.Id,
            Balance = 25m,
            UpdatedAtUtc = Factory.Clock.UtcNow,
        });
        await db.SaveChangesAsync(token);

        var issue = (await ReadIssuesAsync(db, token)).ShouldHaveSingleItem();
        issue.ShouldBe(new ShippingReconciliationIssue("carrier_balance", branch.Id, company.Id, null, 0m, 25m));
    }

    internal static async Task<List<ShippingReconciliationIssue>> ReadIssuesAsync(AppDbContext db, CancellationToken token)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = await ReadScriptAsync("ShippingReconcile.sql", token);
        await using var rows = await command.ExecuteReaderAsync(token);
        var issues = new List<ShippingReconciliationIssue>();
        while (await rows.ReadAsync(token))
        {
            issues.Add(new ShippingReconciliationIssue(rows.GetString(0), rows.GetInt32(1), rows.GetInt32(2),
                rows.IsDBNull(3) ? null : rows.GetInt64(3), rows.IsDBNull(4) ? null : rows.GetDecimal(4),
                rows.IsDBNull(5) ? null : rows.GetDecimal(5)));
        }
        return issues;
    }

    internal static async Task<string> ReadScriptAsync(string resource, CancellationToken token)
    {
        using var script = new StreamReader(typeof(ShippingReconciliationTests).Assembly
            .GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Missing SQL resource: {resource}."));
        return await script.ReadToEndAsync(token);
    }

    internal sealed record ShippingReconciliationIssue(string Code, int BranchId, int CompanyId, long? RecordId,
        decimal? ExpectedAmount, decimal? ActualAmount);
}
