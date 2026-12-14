using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Finance;
using Elmahata.Application.Numbering;
using Elmahata.Application.Printing;
using Elmahata.Application.Settings;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Elmahata.Infrastructure.Persistence.Seeding;

/// <summary>
/// Adds the data the system cannot work without. It only adds what is missing,
/// so it is safe to run on every start and never undoes the owner's changes.
/// </summary>
public sealed class DatabaseSeeder
{
    private const string MainBranchName = "الفرع الرئيسي";
    private const string OwnerSection = "Seed:Owner";
    private const string CashPaymentMethodName = "نقدي";

    private static readonly string[] StarterAttributes = ["اللون", "المقاس", "الموديل", "السعة"];
    private static readonly string[] StarterWallets = ["فودافون كاش", "إنستا باي"];

    private readonly AppDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseSeeder> _logger;

    public DatabaseSeeder(
        AppDbContext context,
        IPasswordHasher passwordHasher,
        IConfiguration configuration,
        ILogger<DatabaseSeeder> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _configuration = configuration;
        _logger = logger;
    }

    /// <param name="requireOwner">Fails when there is no owner and none is configured.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task SeedAsync(bool requireOwner, CancellationToken cancellationToken = default)
    {
        // Everything or nothing. Disposing without a commit rolls the changes back.
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        var branch = await GetOrAddMainBranchAsync(cancellationToken);
        var (permissions, addedCodes) = await SyncPermissionsAsync(cancellationToken);
        var ownerRoles = await SyncOwnerRolesAsync(permissions, cancellationToken);
        await SyncCashierRoleAsync(permissions, addedCodes, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        await AddMissingPrintProfilesAsync(branch.Id, cancellationToken);
        await AddMissingSequencesAsync(cancellationToken);
        await AddMissingGovernoratesAsync(cancellationToken);
        await AddMissingExpenseCategoriesAsync(cancellationToken);
        await AddStarterAttributesAsync(cancellationToken);
        await AddPaymentMethodsAsync(cancellationToken);
        await AddMissingSettingsAsync(cancellationToken);
        await SyncOwnerUsersAsync(ownerRoles, requireOwner, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static void Grant(Role role, IEnumerable<Permission> permissions)
    {
        var granted = role.RolePermissions.Select(link => link.PermissionId).ToHashSet();

        foreach (var permission in permissions.Where(item => !granted.Contains(item.Id)))
        {
            role.RolePermissions.Add(new RolePermission { Permission = permission });
        }
    }

    private async Task<Branch> GetOrAddMainBranchAsync(CancellationToken cancellationToken)
    {
        var branch = await _context.Branches
            .SingleOrDefaultAsync(item => item.IsMain, cancellationToken);

        if (branch is null)
        {
            branch = new Branch { Name = MainBranchName, IsMain = true };
            _context.Branches.Add(branch);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return branch;
    }

    private async Task<(List<Permission> Permissions, HashSet<string> AddedCodes)> SyncPermissionsAsync(
        CancellationToken cancellationToken)
    {
        var existing = await _context.Permissions
            .ToDictionaryAsync(item => item.Code, cancellationToken);
        var permissions = new List<Permission>();
        var addedCodes = new HashSet<string>();

        foreach (var definition in PermissionCatalog.All)
        {
            if (!existing.TryGetValue(definition.Code, out var permission))
            {
                permission = new Permission { Code = definition.Code };
                _context.Permissions.Add(permission);
                addedCodes.Add(definition.Code);
            }

            // The catalog decides how a permission is described.
            permission.Scope = definition.Scope;
            permission.Module = definition.Module;
            permission.Page = definition.Page;
            permission.Action = definition.Action;
            permission.NameAr = definition.NameAr;
            permission.IsOwnerOnly = definition.IsOwnerOnly;
            permissions.Add(permission);
        }

        await _context.SaveChangesAsync(cancellationToken);

        return (permissions, addedCodes);
    }

    private async Task<List<Role>> SyncOwnerRolesAsync(
        List<Permission> permissions,
        CancellationToken cancellationToken)
    {
        var roles = new List<Role>();

        foreach (var scope in Enum.GetValues<PermissionScope>())
        {
            var (role, _) = await GetOrAddSystemRoleAsync(
                SystemRoles.Owner,
                scope,
                "صاحب المحل: كل الصلاحيات",
                cancellationToken);

            Grant(role, permissions.Where(permission => permission.Scope == scope));
            roles.Add(role);
        }

        return roles;
    }

    private async Task SyncCashierRoleAsync(
        List<Permission> permissions,
        HashSet<string> addedCodes,
        CancellationToken cancellationToken)
    {
        var (role, isNew) = await GetOrAddSystemRoleAsync(
            SystemRoles.Cashier,
            PermissionScope.Desktop,
            "كاشير المحل",
            cancellationToken);

        // An existing role only gets permissions that are new to the system,
        // so a permission the owner removed does not come back.
        Grant(
            role,
            permissions.Where(permission =>
                SystemRoles.CashierPermissions.Contains(permission.Code)
                && (isNew || addedCodes.Contains(permission.Code))));
    }

    private async Task<(Role Role, bool IsNew)> GetOrAddSystemRoleAsync(
        string name,
        PermissionScope scope,
        string description,
        CancellationToken cancellationToken)
    {
        var role = await _context.Roles
            .Include(item => item.RolePermissions)
            .SingleOrDefaultAsync(item => item.Scope == scope && item.Name == name, cancellationToken);

        if (role is not null)
        {
            return (role, false);
        }

        role = new Role { Name = name, Scope = scope, IsSystem = true, Description = description };
        _context.Roles.Add(role);

        return (role, true);
    }

    private async Task AddMissingPrintProfilesAsync(int branchId, CancellationToken cancellationToken)
    {
        // Seeding runs without a user, so the branch filter must be bypassed.
        var existingKinds = await _context.PrintProfiles
            .IgnoreQueryFilters()
            .Where(profile => profile.BranchId == branchId)
            .Select(profile => profile.Kind)
            .ToListAsync(cancellationToken);

        _context.PrintProfiles.AddRange(
            DefaultPrintProfiles.Create(branchId)
                .Where(profile => !existingKinds.Contains(profile.Kind)));
    }

    private async Task AddMissingExpenseCategoriesAsync(CancellationToken cancellationToken)
    {
        var branches = await _context.Branches.ToListAsync(cancellationToken);
        var present = (await _context.ExpenseCategories.IgnoreQueryFilters()
                .Where(category => category.SystemKind != null)
                .Select(category => new { category.BranchId, category.SystemKind })
                .ToListAsync(cancellationToken))
            .Select(category => (category.BranchId, category.SystemKind))
            .ToHashSet();

        _context.ExpenseCategories.AddRange(branches.SelectMany(DefaultExpenseCategories.Create)
            .Where(category => !present.Contains((category.BranchId, category.SystemKind))));
    }

    private async Task AddMissingGovernoratesAsync(CancellationToken cancellationToken)
    {
        var existingCodes = await _context.Governorates.Select(row => row.Code).ToListAsync(cancellationToken);
        _context.Governorates.AddRange(DefaultGovernorates.Missing(existingCodes));
    }

    // Every branch gets the sequences it lacks. An existing one keeps the last number it reached.
    private async Task AddMissingSequencesAsync(CancellationToken cancellationToken)
    {
        var branchIds = await _context.Branches
            .Select(branch => branch.Id)
            .ToListAsync(cancellationToken);
        var existing = (await _context.DocumentSequences
                .Where(sequence => sequence.Year == DefaultDocumentSequences.ContinuousYear)
                .Select(sequence => new { sequence.BranchId, sequence.DocType })
                .ToListAsync(cancellationToken))
            .Select(sequence => (sequence.BranchId, sequence.DocType))
            .ToHashSet();

        _context.DocumentSequences.AddRange(
            branchIds
                .SelectMany(DefaultDocumentSequences.Create)
                .Where(sequence => !existing.Contains((sequence.BranchId, sequence.DocType))));
    }

    // Only while there are no attributes at all, so the owner's list is never added to.
    private async Task AddStarterAttributesAsync(CancellationToken cancellationToken)
    {
        if (await _context.VariantAttributes.AnyAsync(cancellationToken))
        {
            return;
        }

        _context.VariantAttributes.AddRange(
            StarterAttributes.Select((name, index) =>
                new VariantAttribute { Name = name, DisplayOrder = index + 1 }));
    }

    // System Cash is always ensured; starter wallets are seeded only when the table is empty.
    private async Task AddPaymentMethodsAsync(CancellationToken cancellationToken)
    {
        var isEmpty = !await _context.PaymentMethods.AnyAsync(cancellationToken);

        if (isEmpty)
        {
            _context.PaymentMethods.Add(new PaymentMethod
            {
                Name = CashPaymentMethodName,
                Kind = PaymentMethodKind.Cash,
                IsSystem = true,
                DisplayOrder = 1,
            });

            _context.PaymentMethods.AddRange(
                StarterWallets.Select((name, index) => new PaymentMethod
                {
                    Name = name,
                    Kind = PaymentMethodKind.Wallet,
                    IsSystem = false,
                    DisplayOrder = index + 2,
                }));

            return;
        }

        var hasSystemCash = await _context.PaymentMethods.AnyAsync(
            method => method.IsSystem && method.Kind == PaymentMethodKind.Cash,
            cancellationToken);

        if (!hasSystemCash)
        {
            _context.PaymentMethods.Add(new PaymentMethod
            {
                Name = CashPaymentMethodName,
                Kind = PaymentMethodKind.Cash,
                IsSystem = true,
                DisplayOrder = 1,
            });
        }
    }

    private async Task AddMissingSettingsAsync(CancellationToken cancellationToken)
    {
        var existingKeys = await _context.AppSettings
            .IgnoreQueryFilters()
            .Where(setting => setting.BranchId == null)
            .Select(setting => setting.Key)
            .ToListAsync(cancellationToken);

        _context.AppSettings.AddRange(
            DefaultSettings.General
                .Where(setting => !existingKeys.Contains(setting.Key))
                .Select(setting => new AppSetting { Key = setting.Key, Value = setting.Value }));
    }

    private async Task SyncOwnerUsersAsync(
        List<Role> ownerRoles,
        bool requireOwner,
        CancellationToken cancellationToken)
    {
        var owners = await _context.Users
            .Include(user => user.UserRoles)
            .Where(user => user.UserType == UserType.Owner)
            .ToListAsync(cancellationToken);

        if (owners.Count == 0)
        {
            var owner = CreateConfiguredOwner(requireOwner);

            if (owner is null)
            {
                return;
            }

            _context.Users.Add(owner);
            owners.Add(owner);
        }

        foreach (var owner in owners)
        {
            foreach (var role in ownerRoles.Where(
                role => owner.UserRoles.All(link => link.RoleId != role.Id)))
            {
                owner.UserRoles.Add(new UserRole { Role = role });
            }
        }
    }

    // Used only while no owner exists. The password is never logged.
    private User? CreateConfiguredOwner(bool requireOwner)
    {
        var fullName = _configuration[$"{OwnerSection}:FullName"];
        var userName = _configuration[$"{OwnerSection}:UserName"];
        var password = _configuration[$"{OwnerSection}:Password"];

        if (string.IsNullOrWhiteSpace(fullName)
            || string.IsNullOrWhiteSpace(userName)
            || string.IsNullOrWhiteSpace(password))
        {
            const string message =
                "No owner exists. Configure Seed:Owner:FullName, Seed:Owner:UserName and Seed:Owner:Password.";

            if (requireOwner)
            {
                throw new InvalidOperationException(message);
            }

            _logger.LogWarning(message);

            return null;
        }

        var violations = PasswordPolicy.Check(password, userName);

        if (violations.Count > 0)
        {
            throw new InvalidOperationException(
                $"Seed:Owner:Password breaks these rules: {string.Join(", ", violations)}.");
        }

        return new User
        {
            FullName = fullName.Trim(),
            UserName = userName,
            PasswordHash = _passwordHasher.Hash(password),
            UserType = UserType.Owner,
            MustChangePassword = true,
        };
    }
}
