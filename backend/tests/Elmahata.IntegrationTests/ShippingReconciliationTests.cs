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

        using var script = new StreamReader(typeof(ShippingReconciliationTests).Assembly
            .GetManifestResourceStream("ShippingReconcile.sql")!);
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = await script.ReadToEndAsync(token);
        await using var rows = await command.ExecuteReaderAsync(token);
        (await rows.ReadAsync(token)).ShouldBeTrue();
        rows.GetString(0).ShouldBe("carrier_balance");
        rows.GetInt32(1).ShouldBe(branch.Id);
        rows.GetInt32(2).ShouldBe(company.Id);
        rows.GetDecimal(4).ShouldBe(0m);
        rows.GetDecimal(5).ShouldBe(25m);
        (await rows.ReadAsync(token)).ShouldBeFalse();
    }
}
