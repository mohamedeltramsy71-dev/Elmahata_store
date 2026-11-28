using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Idempotency;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Printing;
using Elmahata.Domain.Settings;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Elmahata.Application.Abstractions;

/// <summary>The database as seen by application services.</summary>
public interface IAppDbContext
{
    DbSet<Branch> Branches { get; }

    DbSet<User> Users { get; }

    DbSet<Role> Roles { get; }

    DbSet<Permission> Permissions { get; }

    DbSet<RolePermission> RolePermissions { get; }

    DbSet<UserRole> UserRoles { get; }

    DbSet<UserPermission> UserPermissions { get; }

    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<CustomerAccount> CustomerAccounts { get; }

    DbSet<CustomerPasswordReset> CustomerPasswordResets { get; }

    DbSet<Terminal> Terminals { get; }

    DbSet<Shift> Shifts { get; }

    DbSet<ActivityLog> ActivityLogs { get; }

    DbSet<PrintProfile> PrintProfiles { get; }

    DbSet<BarcodeLabelSettings> BarcodeLabelSettings { get; }

    DbSet<ReceiptSettings> ReceiptSettings { get; }

    DbSet<TerminalPrinter> TerminalPrinters { get; }

    DbSet<AppSetting> AppSettings { get; }

    DbSet<DocumentSequence> DocumentSequences { get; }

    DbSet<IdempotencyKey> IdempotencyKeys { get; }

    /// <summary>Gives access to transactions.</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
