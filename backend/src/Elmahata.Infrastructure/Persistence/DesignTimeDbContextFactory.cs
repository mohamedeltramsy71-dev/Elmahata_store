using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>Used only by the Entity Framework command line tools.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    private const string ConnectionStringVariable = "ConnectionStrings__Default";

    // Creating a migration does not connect, so a local address without secrets is enough.
    private const string LocalConnectionString =
        "Server=localhost;Database=Elmahata;Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable(ConnectionStringVariable) ?? LocalConnectionString;

        ConnectionStringPolicy.Validate(connectionString);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new AppDbContext(options, new DesignTimeUser());
    }

    private sealed class DesignTimeUser : ICurrentUser
    {
        public bool IsAuthenticated => false;

        public int? UserId => null;

        public int? BranchId => null;

        public bool HasAllBranchAccess => false;
    }
}
