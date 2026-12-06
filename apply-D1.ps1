$ErrorActionPreference = 'Stop'
$branch = git branch --show-current
if ($branch -ne 'g2-phase-d-stock') { throw "Wrong branch: $branch" }
if (-not (Test-Path 'backend/src')) { throw 'Run this script from the repository root.' }
$files = [ordered]@{}
$old = @{}
$files['backend/src/Elmahata.API/Errors/GlobalExceptionHandler.cs'] = @'
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace Elmahata.API.Errors;

/// <summary>
/// Answers every unhandled exception without any detail from inside the server.
/// The exception itself is logged by the exception handling middleware.
/// </summary>
internal sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ISaveConflictDetector _conflicts;

    public GlobalExceptionHandler(ISaveConflictDetector conflicts)
    {
        _conflicts = conflicts;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // The client left, so nobody reads the response.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

            return true;
        }

        var (status, code, message) = Describe(exception);
        await ApiProblem.WriteAsync(httpContext, status, code, message);

        return true;
    }

    private (int Status, string Code, string Message) Describe(Exception exception)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            return (badRequest.StatusCode, ErrorCodes.BadRequest, "تعذّر قراءة الطلب.");
        }

        return _conflicts.Detect(exception) switch
        {
            SaveConflict.Concurrency => (
                StatusCodes.Status409Conflict,
                ErrorCodes.ConcurrencyConflict,
                "البيانات اتغيرت أثناء الحفظ. حدّث الصفحة وحاول مرة أخرى."),
            SaveConflict.LockConflict => (
                StatusCodes.Status409Conflict,
                ErrorCodes.LockConflict,
                "كان فيه عملية تانية على نفس الصنف في نفس الوقت. حاول مرة أخرى."),
            SaveConflict.DuplicateValue => (
                StatusCodes.Status409Conflict,
                ErrorCodes.DuplicateValue,
                "هذه القيمة مسجلة بالفعل."),
            _ => (
                StatusCodes.Status500InternalServerError,
                ErrorCodes.InternalError,
                "حدث خطأ غير متوقع. حاول مرة أخرى."),
        };
    }
}
'@
$old['backend/src/Elmahata.API/Errors/GlobalExceptionHandler.cs'] = '0761A66E866CBA4774722728F5A2B7E57751B3DF2FB194882DCAB2E70E85E0BA'
$files['backend/src/Elmahata.Application/Abstractions/ISaveConflictDetector.cs'] = @'
namespace Elmahata.Application.Abstractions;

/// <summary>Why the database refused to save.</summary>
public enum SaveConflict
{
    /// <summary>Someone else changed the same row first.</summary>
    Concurrency = 1,

    /// <summary>A value that must be unique already exists.</summary>
    DuplicateValue = 2,

    /// <summary>The database stopped the operation because another one held the same rows: a deadlock or a lock timeout.</summary>
    LockConflict = 3,
}

public interface ISaveConflictDetector
{
    /// <summary>Returns null when the failure is not a conflict.</summary>
    SaveConflict? Detect(Exception exception);
}
'@
$old['backend/src/Elmahata.Application/Abstractions/ISaveConflictDetector.cs'] = '9E7090D9D44B4DA249883EFC71579A55D822EC38216E3A3C51E4C8572165EAE1'
$files['backend/src/Elmahata.Application/Abstractions/IStockRowLock.cs'] = @'
using Elmahata.Application.Stock;

namespace Elmahata.Application.Abstractions;

/// <summary>
/// Locks stock rows until the current transaction ends, so that operations on the same rows
/// run one at a time. The rows are locked in the fixed order of <see cref="StockLockOrder"/>,
/// whatever the order they are given in, and a row that does not exist yet is locked too.
/// </summary>
public interface IStockRowLock
{
    /// <exception cref="InvalidOperationException">There is no transaction.</exception>
    Task LockAsync(IEnumerable<StockLockTarget> targets, CancellationToken cancellationToken = default);
}
'@
$files['backend/src/Elmahata.Application/Common/ErrorCodes.cs'] = @'
namespace Elmahata.Application.Common;

/// <summary>
/// Stable codes returned to clients. Clients depend on them, so existing values never change.
/// Feature specific codes are added together with their feature.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";

    // Requests and unexpected failures
    public const string BadRequest = "bad_request";
    public const string MethodNotAllowed = "method_not_allowed";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string ConcurrencyConflict = "concurrency_conflict";
    public const string DuplicateValue = "duplicate_value";
    public const string TooManyRequests = "too_many_requests";
    public const string InternalError = "internal_error";

    // Authentication
    public const string InvalidCredentials = "invalid_credentials";
    public const string AccountLocked = "account_locked";
    public const string AccountDisabled = "account_disabled";
    public const string InvalidRefreshToken = "invalid_refresh_token";
    public const string WrongCurrentPassword = "wrong_current_password";
    public const string PasswordUnchanged = "password_unchanged";

    // User management
    public const string UserNameTaken = "user_name_taken";
    public const string EmailTaken = "email_taken";
    public const string OwnerProtected = "owner_protected";
    public const string CannotDeactivateSelf = "cannot_deactivate_self";

    // Roles
    public const string RoleNameTaken = "role_name_taken";
    public const string SystemRoleLocked = "system_role_locked";
    public const string RoleInUse = "role_in_use";

    // Branches
    public const string BranchNameTaken = "branch_name_taken";
    public const string MainBranchProtected = "main_branch_protected";
    public const string BranchHasActiveUsers = "branch_has_active_users";
    public const string BranchHasOpenShift = "branch_has_open_shift";

    // Catalog
    public const string CategoryNameTaken = "category_name_taken";
    public const string CategoryHasChildren = "category_has_children";
    public const string CategoryHasProducts = "category_has_products";
    public const string BrandNameTaken = "brand_name_taken";
    public const string BrandInUse = "brand_in_use";
    public const string VariantAttributeNameTaken = "variant_attribute_name_taken";
    public const string VariantAttributeValueTaken = "variant_attribute_value_taken";
    public const string VariantAlreadyExists = "variant_already_exists";
    public const string ProductHasManyVariants = "product_has_many_variants";
    public const string ProductHasNoOptions = "product_has_no_options";
    public const string SerialTrackingLocked = "serial_tracking_locked";
    public const string ProductCodeTaken = "product_code_taken";
    public const string LockConflict = "lock_conflict";

    // Terminals and shifts
    public const string MachineKeyTaken = "machine_key_taken";
    public const string TerminalInactive = "terminal_inactive";
    public const string TerminalHasOpenShift = "terminal_has_open_shift";
    public const string BranchInactive = "branch_inactive";
    public const string ShiftAlreadyOpen = "shift_already_open";
    public const string TerminalBusy = "terminal_busy";
    public const string ShiftAlreadyClosed = "shift_already_closed";
    public const string CloseNoteRequired = "close_note_required";
    public const string UserHasOpenShift = "user_has_open_shift";

    // Print profiles
    public const string PrintProfileNameTaken = "print_profile_name_taken";
    public const string PrintProfileIsDefault = "print_profile_is_default";
    public const string PrintProfileInactive = "print_profile_inactive";
    public const string PrintProfileInUse = "print_profile_in_use";

    // Repeated operations
    public const string IdempotencyKeyRequired = "idempotency_key_required";
    public const string InvalidIdempotencyKey = "invalid_idempotency_key";
    public const string IdempotencyKeyReused = "idempotency_key_reused";

    // Client version
    public const string ClientVersionRequired = "client_version_required";
    public const string InvalidClientVersion = "invalid_client_version";
    public const string ClientUpgradeRequired = "client_upgrade_required";
}
'@
$old['backend/src/Elmahata.Application/Common/ErrorCodes.cs'] = 'B8D8D2CB872C0134E0DF876FF4BB49B406B8140D727657DDFAA9D220DC22B6A1'
$files['backend/src/Elmahata.Application/Stock/StockLockOrder.cs'] = @'
namespace Elmahata.Application.Stock;

/// <summary>
/// The one order in which stock rows are locked, so that two operations never wait for each other.
/// By variant, then branch, then goods, storage and branch cost. The cost of the company comes last.
/// </summary>
public static class StockLockOrder
{
    public static IReadOnlyList<StockLockTarget> Sort(IEnumerable<StockLockTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        var distinct = targets.Distinct().ToList();

        foreach (var target in distinct)
        {
            Validate(target);
        }

        return distinct
            .OrderBy(target => target.Kind == StockRowKind.CompanyCost ? 1 : 0)
            .ThenBy(target => target.VariantId)
            .ThenBy(target => target.BranchId)
            .ThenBy(target => target.Kind)
            .ToList();
    }

    private static void Validate(StockLockTarget target)
    {
        if (!Enum.IsDefined(target.Kind))
        {
            throw new ArgumentException("The kind of the row is not known.", nameof(target));
        }

        if (target.VariantId <= 0)
        {
            throw new ArgumentException("A stock row needs a variant.", nameof(target));
        }

        var needsBranch = target.Kind != StockRowKind.CompanyCost;

        if (needsBranch ? target.BranchId <= 0 : target.BranchId != 0)
        {
            throw new ArgumentException(
                needsBranch ? "This row needs a branch." : "The cost of the company has no branch.",
                nameof(target));
        }
    }
}
'@
$files['backend/src/Elmahata.Application/Stock/StockLockTarget.cs'] = @'
namespace Elmahata.Application.Stock;

/// <summary>The kind of row a stock operation locks.</summary>
public enum StockRowKind
{
    Goods = 1,
    Storage = 2,
    BranchCost = 3,
    CompanyCost = 4,
}

/// <summary>One row to lock. The cost of the company belongs to no branch, so its branch is zero.</summary>
public readonly record struct StockLockTarget(int VariantId, int BranchId, StockRowKind Kind)
{
    public static StockLockTarget Goods(int variantId, int branchId) => new(variantId, branchId, StockRowKind.Goods);

    public static StockLockTarget Storage(int variantId, int branchId) => new(variantId, branchId, StockRowKind.Storage);

    public static StockLockTarget BranchCost(int variantId, int branchId) =>
        new(variantId, branchId, StockRowKind.BranchCost);

    public static StockLockTarget CompanyCost(int variantId) => new(variantId, 0, StockRowKind.CompanyCost);
}
'@
$files['backend/src/Elmahata.Infrastructure/DependencyInjection.cs'] = @'
using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Authentication;
using Elmahata.Application.Numbering;
using Elmahata.Application.Time;
using Elmahata.Infrastructure.Numbering;
using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Interceptors;
using Elmahata.Infrastructure.Persistence.Seeding;
using Elmahata.Infrastructure.Security;
using Elmahata.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Elmahata.Infrastructure;

public static class DependencyInjection
{
    private const string ConnectionStringName = "Default";

    /// <summary>Registers the infrastructure services. The host must register the current user.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IBusinessCalendarProvider, BusinessCalendarProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITemporaryPasswordGenerator, TemporaryPasswordGenerator>();
        AddTokens(services);
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<AppendOnlyGuard>();
        services.AddScoped<ClosedShiftGuard>();
        services.AddScoped<ClosedStockCountGuard>();
        services.AddDbContext<AppDbContext>(ConfigureDatabase);
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<IUserLock, UserRowLock>();
        services.AddScoped<IStockRowLock, StockRowLock>();
        services.AddScoped<IDocumentNumberService, DocumentNumberService>();
        services.AddSingleton<ISaveConflictDetector, SaveConflictDetector>();
        services.AddScoped<IDatabasePing, DatabasePing>();
        services.AddScoped<DatabaseSeeder>();

        return services;
    }

    private static void AddTokens(IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<JwtSettings>, JwtSettingsValidator>();
        services.AddOptions<JwtSettings>()
            .Configure<IConfiguration>((settings, configuration) =>
            {
                var section = configuration.GetSection(JwtSettings.SectionName);

                settings.SigningKey = section[nameof(JwtSettings.SigningKey)] ?? string.Empty;
                settings.Issuer = section[nameof(JwtSettings.Issuer)] ?? settings.Issuer;
                settings.Audience = section[nameof(JwtSettings.Audience)] ?? settings.Audience;
                settings.RefreshTokenDays = ReadNumber(
                    section[nameof(JwtSettings.RefreshTokenDays)],
                    settings.RefreshTokenDays);
            })
            .ValidateOnStart();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IRefreshTokenGenerator, RefreshTokenGenerator>();
        services.AddSingleton(provider => new SessionSettings(TimeSpan.FromDays(
            provider.GetRequiredService<IOptions<JwtSettings>>().Value.RefreshTokenDays)));
    }

    // A value that is not a number becomes zero, which the validator rejects.
    private static int ReadNumber(string? value, int defaultValue)
    {
        if (value is null)
        {
            return defaultValue;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;
    }

    // The configuration is read when a context is created, so the host can still override it.
    private static void ConfigureDatabase(IServiceProvider provider, DbContextOptionsBuilder options)
    {
        var connectionString = provider
            .GetRequiredService<IConfiguration>()
            .GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"The connection string '{ConnectionStringName}' is not configured.");

        ConnectionStringPolicy.Validate(connectionString);

        options
            .UseSqlServer(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<AuditInterceptor>(),
                provider.GetRequiredService<AppendOnlyGuard>(),
                provider.GetRequiredService<ClosedShiftGuard>(),
                provider.GetRequiredService<ClosedStockCountGuard>());
    }
}
'@
$old['backend/src/Elmahata.Infrastructure/DependencyInjection.cs'] = '06AA1C3F0FDBA6A3C8933699AFB38DEBA44867FDA74B7D478130585A35079167'
$files['backend/src/Elmahata.Infrastructure/Persistence/SaveConflictDetector.cs'] = @'
using Elmahata.Application.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

internal sealed class SaveConflictDetector : ISaveConflictDetector
{
    // SQL Server error numbers.
    private const int DuplicateKeyInIndex = 2601;
    private const int DuplicateKeyInConstraint = 2627;
    private const int Deadlock = 1205;
    private const int LockTimeout = 1222;

    public SaveConflict? Detect(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => SaveConflict.Concurrency,
        SqlException { Number: Deadlock or LockTimeout }
            or DbUpdateException { InnerException: SqlException { Number: Deadlock or LockTimeout } }
            => SaveConflict.LockConflict,
        DbUpdateException
        {
            InnerException: SqlException { Number: DuplicateKeyInIndex or DuplicateKeyInConstraint },
        } => SaveConflict.DuplicateValue,
        _ => null,
    };
}
'@
$old['backend/src/Elmahata.Infrastructure/Persistence/SaveConflictDetector.cs'] = '849AEF20FAC695AF3A24B8C472CCB676C2DFB6BFDA4F1CED6BBCC7A5DCF07893'
$files['backend/src/Elmahata.Infrastructure/Persistence/StockRowLock.cs'] = @'
using Elmahata.Application.Abstractions;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>
/// Locks the rows with UPDLOCK and HOLDLOCK. HOLDLOCK keeps the lock on a row that does not exist
/// yet too, so two operations cannot both create it. The database keeps the locks until the
/// transaction ends.
/// </summary>
public sealed class StockRowLock : IStockRowLock
{
    private readonly AppDbContext _context;

    public StockRowLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task LockAsync(IEnumerable<StockLockTarget> targets, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);

        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Stock rows can only be locked inside a transaction.");
        }

        foreach (var target in StockLockOrder.Sort(targets))
        {
            await LockOneAsync(target, cancellationToken);
        }
    }

    private Task<int> LockOneAsync(StockLockTarget target, CancellationToken cancellationToken) =>
        target.Kind switch
        {
            StockRowKind.Goods => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [StockLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            StockRowKind.Storage => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [StorageLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            StockRowKind.BranchCost => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [VariantBranchCosts] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            _ => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [VariantCosts] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId}",
                cancellationToken),
        };
}
'@
$files['backend/tests/Elmahata.IntegrationTests/StockRowLockTests.cs'] = @'
using Elmahata.Application.Abstractions;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The stock lock on the real database, with transactions that really wait for each other.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockRowLockTests : DatabaseTest
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public StockRowLockTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Locking_needs_a_transaction()
    {
        await using var scope = CreateScope();
        var rowLock = scope.ServiceProvider.GetRequiredService<IStockRowLock>();

        await Should.ThrowAsync<InvalidOperationException>(
            () => rowLock.LockAsync([StockLockTarget.Goods(1, 1)], Token));
    }

    [Fact]
    public async Task Locking_nothing_is_fine_and_every_kind_of_row_can_be_locked()
    {
        var (branch, variants) = await SeedAsync(1);
        await using var session = await Session.StartAsync(this);

        await session.Lock.LockAsync([], Token);
        await session.Lock.LockAsync(
            [
                StockLockTarget.CompanyCost(variants[0]),
                StockLockTarget.BranchCost(variants[0], branch),
                StockLockTarget.Storage(variants[0], branch),
                StockLockTarget.Goods(variants[0], branch),
            ],
            Token);

        await session.CommitAsync();
    }

    [Fact]
    public async Task A_second_transaction_waits_for_the_first_to_end()
    {
        var (branch, variants) = await SeedAsync(1, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);

        var waiting = second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        var finishedEarly = await Task.WhenAny(waiting, Task.Delay(Wait, Token)) == waiting;
        await first.CommitAsync();
        await waiting.WaitAsync(Limit, Token);

        finishedEarly.ShouldBeFalse();
        await second.CommitAsync();
    }

    [Fact]
    public async Task Different_rows_do_not_wait_for_each_other()
    {
        var (branch, variants) = await SeedAsync(2, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);

        await second.Lock.LockAsync([StockLockTarget.Goods(variants[1], branch)], Token)
            .WaitAsync(Limit, Token);
        var other = second.Lock.LockAsync([StockLockTarget.Storage(variants[0], branch)], Token);
        var finishedEarly = await Task.WhenAny(other, Task.Delay(Wait, Token)) == other;

        finishedEarly.ShouldBeTrue();
        await first.CommitAsync();
        await second.CommitAsync();
    }

    [Fact]
    public async Task A_row_that_does_not_exist_yet_is_locked_so_only_one_operation_creates_it()
    {
        var (branch, variants) = await SeedAsync(1);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);

        var waiting = second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        var finishedEarly = await Task.WhenAny(waiting, Task.Delay(Wait, Token)) == waiting;
        first.Context.StockLevels.Add(new StockLevel
        {
            VariantId = variants[0],
            BranchId = branch,
            Quantity = 5,
            UpdatedAtUtc = DateTime.UtcNow,
        });
        await first.Context.SaveChangesAsync(Token);
        await first.CommitAsync();
        await waiting.WaitAsync(Limit, Token);

        finishedEarly.ShouldBeFalse();
        var level = await second.Context.StockLevels.AsNoTracking()
            .SingleAsync(item => item.VariantId == variants[0], Token);
        level.Quantity.ShouldBe(5);
        await second.CommitAsync();
    }

    [Fact]
    public async Task Rows_given_in_opposite_orders_never_deadlock()
    {
        var (branch, variants) = await SeedAsync(2, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        var targets = new[]
        {
            StockLockTarget.Goods(variants[0], branch),
            StockLockTarget.Goods(variants[1], branch),
        };

        var one = first.Lock.LockAsync(targets, Token);
        var two = second.Lock.LockAsync(targets.Reverse(), Token);
        await Task.WhenAny(one, two).WaitAsync(Limit, Token);
        var winner = one.IsCompleted ? first : second;
        var other = one.IsCompleted ? two : one;
        await winner.CommitAsync();
        await other.WaitAsync(Limit, Token);
        await one;
        await two;
    }

    [Fact]
    public async Task A_deadlock_is_a_lock_conflict()
    {
        var (branch, variants) = await SeedAsync(2, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        await second.Lock.LockAsync([StockLockTarget.Goods(variants[1], branch)], Token);

        // Each one now asks for the row of the other.
        var one = first.Lock.LockAsync([StockLockTarget.Goods(variants[1], branch)], Token);
        var two = second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        var failures = new List<Exception>();

        foreach (var task in new[] { one, two })
        {
            try
            {
                await task.WaitAsync(Limit, Token);
            }
            catch (SqlException exception)
            {
                failures.Add(exception);
            }
        }

        failures.ShouldHaveSingleItem();
        failures[0].ShouldBeOfType<SqlException>().Number.ShouldBe(1205);
        first.Scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>()
            .Detect(failures[0])
            .ShouldBe(SaveConflict.LockConflict);
    }

    [Fact]
    public async Task A_lock_timeout_is_a_lock_conflict()
    {
        var (branch, variants) = await SeedAsync(1, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        await second.Context.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 300", Token);

        var exception = await Should.ThrowAsync<SqlException>(
            () => second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token));

        exception.Number.ShouldBe(1222);
        second.Scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>()
            .Detect(exception)
            .ShouldBe(SaveConflict.LockConflict);
    }

    private async Task<(int Branch, List<int> Variants)> SeedAsync(int variantCount, bool withLevels = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Lock branch" };
        var products = new List<Product>();

        for (var index = 0; index < variantCount; index++)
        {
            var name = $"Product {index}";
            var product = new Product { Name = name, SearchText = name.ToLowerInvariant() };
            product.Variants.Add(new ProductVariant
            {
                AttributesKey = string.Empty,
                DisplayName = name,
                SearchText = name.ToLowerInvariant(),
                IsDefault = true,
                SalePrice = 10m,
                MinSalePrice = 5m,
            });
            products.Add(product);
        }

        context.Branches.Add(branch);
        context.Products.AddRange(products);
        await context.SaveChangesAsync(Token);

        var variants = products.Select(product => product.Variants.Single().Id).ToList();

        if (withLevels)
        {
            foreach (var variant in variants)
            {
                context.StockLevels.Add(new StockLevel
                {
                    VariantId = variant,
                    BranchId = branch.Id,
                    Quantity = 10,
                    UpdatedAtUtc = DateTime.UtcNow,
                });
                context.StorageLevels.Add(new StorageLevel
                {
                    VariantId = variant,
                    BranchId = branch.Id,
                    Quantity = 10,
                    UpdatedAtUtc = DateTime.UtcNow,
                });
            }

            await context.SaveChangesAsync(Token);
        }

        return (branch.Id, variants);
    }

    // One operation: its own scope, connection and transaction.
    private sealed class Session : IAsyncDisposable
    {
        private readonly Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction _transaction;

        private Session(
            AsyncServiceScope scope,
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
        {
            Scope = scope;
            _transaction = transaction;
            Context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Lock = scope.ServiceProvider.GetRequiredService<IStockRowLock>();
        }

        public AsyncServiceScope Scope { get; }

        public AppDbContext Context { get; }

        public IStockRowLock Lock { get; }

        public static async Task<Session> StartAsync(StockRowLockTests test)
        {
            var scope = test.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var transaction = await context.Database.BeginTransactionAsync(Token);

            return new Session(scope, transaction);
        }

        public Task CommitAsync() => _transaction.CommitAsync(Token);

        public async ValueTask DisposeAsync()
        {
            await _transaction.DisposeAsync();
            await Scope.DisposeAsync();
        }
    }
}
'@
$files['backend/tests/Elmahata.UnitTests/Stock/StockLockOrderTests.cs'] = @'
using Elmahata.Application.Stock;
using Shouldly;

namespace Elmahata.UnitTests.Stock;

public class StockLockOrderTests
{
    [Fact]
    public void Rows_are_ordered_by_variant_then_branch_then_kind()
    {
        var sorted = StockLockOrder.Sort(new[]
        {
            StockLockTarget.BranchCost(2, 1),
            StockLockTarget.Storage(1, 2),
            StockLockTarget.Goods(1, 2),
            StockLockTarget.Goods(1, 1),
            StockLockTarget.Storage(2, 1),
            StockLockTarget.Goods(2, 1),
        });

        sorted.ShouldBe(new[]
        {
            StockLockTarget.Goods(1, 1),
            StockLockTarget.Goods(1, 2),
            StockLockTarget.Storage(1, 2),
            StockLockTarget.Goods(2, 1),
            StockLockTarget.Storage(2, 1),
            StockLockTarget.BranchCost(2, 1),
        });
    }

    [Fact]
    public void The_cost_of_the_company_comes_last_whatever_its_variant()
    {
        var sorted = StockLockOrder.Sort(new[]
        {
            StockLockTarget.CompanyCost(1),
            StockLockTarget.Goods(9, 1),
            StockLockTarget.CompanyCost(9),
            StockLockTarget.BranchCost(5, 3),
        });

        sorted.ShouldBe(new[]
        {
            StockLockTarget.BranchCost(5, 3),
            StockLockTarget.Goods(9, 1),
            StockLockTarget.CompanyCost(1),
            StockLockTarget.CompanyCost(9),
        });
    }

    [Fact]
    public void The_same_order_comes_from_any_input_order_and_repeated_rows_count_once()
    {
        var targets = new[]
        {
            StockLockTarget.Goods(3, 2),
            StockLockTarget.Storage(1, 1),
            StockLockTarget.CompanyCost(3),
            StockLockTarget.Goods(3, 2),
        };

        var forward = StockLockOrder.Sort(targets);
        var backward = StockLockOrder.Sort(targets.Reverse());

        forward.Count.ShouldBe(3);
        backward.ShouldBe(forward);
    }

    [Fact]
    public void A_row_that_does_not_make_sense_is_refused()
    {
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(0, 1, StockRowKind.Goods)]));
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(1, 0, StockRowKind.Goods)]));
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(1, 2, StockRowKind.CompanyCost)]));
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(1, 1, (StockRowKind)9)]));
    }

    [Fact]
    public void Nothing_to_lock_is_fine()
    {
        StockLockOrder.Sort([]).ShouldBeEmpty();
    }
}
'@

# Check everything before writing anything.
$sha = [Security.Cryptography.SHA256]::Create()
foreach ($path in $files.Keys) {
    $full = Join-Path (Get-Location) $path
    if ($old.ContainsKey($path)) {
        if (-not (Test-Path $full)) { throw "Missing: $path" }
        $text = [IO.File]::ReadAllText($full).Replace("`r`n", "`n").TrimEnd()
        $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '')
        if ($hash -ne $old[$path]) { throw "Unexpected content, nothing was written: $path" }
    }
    elseif (Test-Path $full) { throw "Already exists, nothing was written: $path" }
}
$utf8 = New-Object Text.UTF8Encoding $false
foreach ($path in $files.Keys) {
    $full = Join-Path (Get-Location) $path
    New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
    [IO.File]::WriteAllText($full, ($files[$path] -replace "`r?`n", "`r`n") + "`r`n", $utf8)
}
Write-Host "Written: $($files.Count) files"
