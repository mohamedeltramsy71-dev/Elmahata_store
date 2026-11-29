using Elmahata.Application.Abstractions;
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

namespace Elmahata.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext, IAppDbContext
{
    private readonly ICurrentUser _currentUser;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser)
        : base(options)
    {
        _currentUser = currentUser;
    }

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();

    public DbSet<CustomerPasswordReset> CustomerPasswordResets => Set<CustomerPasswordReset>();

    public DbSet<Terminal> Terminals => Set<Terminal>();

    public DbSet<Shift> Shifts => Set<Shift>();

    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    public DbSet<PrintProfile> PrintProfiles => Set<PrintProfile>();

    public DbSet<BarcodeLabelSettings> BarcodeLabelSettings => Set<BarcodeLabelSettings>();

    public DbSet<ReceiptSettings> ReceiptSettings => Set<ReceiptSettings>();

    public DbSet<TerminalPrinter> TerminalPrinters => Set<TerminalPrinter>();

    public DbSet<AppSetting> AppSettings => Set<AppSetting>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();

    // Read by the query filters on every query, so they always follow the current user.
    private bool HasAllBranchAccess => _currentUser.HasAllBranchAccess;

    private int? CurrentBranchId => _currentUser.BranchId;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ApplyQueryFilters(modelBuilder);
    }

    // EF Core 8 allows one filter per entity, so every filter is defined here and only here.
    private void ApplyQueryFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerAccount>().HasQueryFilter(
            account => !account.IsDeleted);

        modelBuilder.Entity<CustomerPasswordReset>().HasQueryFilter(
            reset => !reset.CustomerAccount.IsDeleted);

        modelBuilder.Entity<Terminal>().HasQueryFilter(
            terminal => HasAllBranchAccess
                || (CurrentBranchId != null && terminal.BranchId == CurrentBranchId));

        modelBuilder.Entity<Shift>().HasQueryFilter(
            shift => HasAllBranchAccess
                || (CurrentBranchId != null && shift.BranchId == CurrentBranchId));

        modelBuilder.Entity<PrintProfile>().HasQueryFilter(
            profile => HasAllBranchAccess
                || (CurrentBranchId != null && profile.BranchId == CurrentBranchId));

        modelBuilder.Entity<BarcodeLabelSettings>().HasQueryFilter(
            settings => HasAllBranchAccess
                || (CurrentBranchId != null && settings.PrintProfile.BranchId == CurrentBranchId));

        modelBuilder.Entity<ReceiptSettings>().HasQueryFilter(
            settings => HasAllBranchAccess
                || (CurrentBranchId != null && settings.PrintProfile.BranchId == CurrentBranchId));

        modelBuilder.Entity<TerminalPrinter>().HasQueryFilter(
            printer => HasAllBranchAccess
                || (CurrentBranchId != null && printer.Terminal.BranchId == CurrentBranchId));

        modelBuilder.Entity<ActivityLog>().HasQueryFilter(
            log => HasAllBranchAccess
                || (CurrentBranchId != null && log.BranchId == CurrentBranchId));

        // Global settings are visible to everyone.
        modelBuilder.Entity<AppSetting>().HasQueryFilter(
            setting => HasAllBranchAccess
                || setting.BranchId == null
                || setting.BranchId == CurrentBranchId);
    }
}
