using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Authentication;
using Elmahata.Application.Finance;
using Elmahata.Application.Imports;
using Elmahata.Application.Numbering;
using Elmahata.Application.Sales;
using Elmahata.Application.Time;
using Elmahata.Application.WebStore;
using Elmahata.Infrastructure.Exports;
using Elmahata.Infrastructure.Imports;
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
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, bool requireVerifiedSqlTransport = false)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IBusinessCalendarProvider, BusinessCalendarProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITemporaryPasswordGenerator, TemporaryPasswordGenerator>();
        AddTokens(services);
        AddPiiProtection(services);
        services.AddScoped<WebBranchScope>();
        services.AddSingleton<IWebGuestTokenGenerator, WebGuestTokenGenerator>();
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<AppendOnlyGuard>();
        services.AddScoped<ServiceDirectoryGuard>();
        services.AddScoped<ClosedShiftGuard>();
        services.AddScoped<ClosedStockCountGuard>();
        services.AddDbContext<AppDbContext>((provider, options) => ConfigureDatabase(provider, options, requireVerifiedSqlTransport));
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<IUserLock, UserRowLock>();
        services.AddScoped<ICustomerAccountLock, CustomerAccountRowLock>();
        services.AddScoped<IStockRowLock, StockRowLock>();
        services.AddScoped<ISerialLock, SerialLock>();
        services.AddScoped<ISupplierBalanceLock, SupplierBalanceLock>();
        services.AddScoped<ICustomerBalanceLock, CustomerBalanceLock>();
        services.AddScoped<IShiftRowLock, ShiftRowLock>();
        services.AddScoped<IFinanceRowLocks, FinanceRowLocks>();
        services.AddScoped<IShippingRowLocks, ShippingRowLocks>();
        services.AddScoped<IServiceProviderRowLocks, ServiceProviderRowLocks>();
        services.AddScoped<MoneyPostingService>();
        services.AddScoped<FinanceActivationService>();
        services.AddScoped<DrawerReconciliation>();
        services.AddScoped<CashboxService>();
        services.AddScoped<WalletService>();
        services.AddScoped<ExpenseCategoryService>();
        services.AddScoped<ExpenseService>();
        services.AddScoped<ExpenseReader>();
        services.AddScoped<EmployeeService>();
        services.AddScoped<EmployeeAdvanceService>();
        services.AddScoped<PayrollService>();
        services.AddScoped<PayrollPaymentService>();
        services.AddScoped<EmployeeStatementService>();
        services.AddScoped<FinanceReportReader>();
        services.AddScoped<FinanceProfitReader>();
        services.AddScoped<FinancePositionReader>();
        services.AddScoped<PaymentMoneyPosting>();
        services.AddScoped<ISaleInvoiceLock, SaleInvoiceLock>();
        services.AddScoped<IPromotionBenefitLock, PromotionBenefitLock>();
        services.AddScoped<IDocumentNumberService, DocumentNumberService>();
        services.AddSingleton<ISaveConflictDetector, SaveConflictDetector>();
        services.AddScoped<IDatabasePing, DatabasePing>();
        services.AddScoped<DatabaseSeeder>();
        services.AddSingleton<ISaleDocumentFiles, SaleDocumentFiles>();
        services.AddSingleton<IFinanceReportFiles, FinanceReportFiles>();
        services.AddSingleton<IProductSheetReader, ClosedXmlProductSheetReader>();
        services.AddSingleton<IProductSheetTemplate, ClosedXmlProductSheetTemplate>();
        services.AddSingleton<IFileHasher, Sha256FileHasher>();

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

    private static void AddPiiProtection(IServiceCollection services)
    {
        services.AddSingleton<IValidateOptions<PiiEncryptionSettings>, PiiEncryptionSettingsValidator>();
        services.AddOptions<PiiEncryptionSettings>()
            .Configure<IConfiguration>((settings, configuration) =>
            {
                var section = configuration.GetSection(PiiEncryptionSettings.SectionName);
                settings.PiiEncryptionKey = section[nameof(PiiEncryptionSettings.PiiEncryptionKey)] ?? string.Empty;
            })
            .ValidateOnStart();
        services.AddSingleton<IPiiProtector, AesGcmPiiProtector>();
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
    private static void ConfigureDatabase(IServiceProvider provider, DbContextOptionsBuilder options, bool requireVerifiedSqlTransport)
    {
        var connectionString = provider
            .GetRequiredService<IConfiguration>()
            .GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"The connection string '{ConnectionStringName}' is not configured.");

        ConnectionStringPolicy.Validate(connectionString, requireVerifiedSqlTransport);

        options
            .UseSqlServer(connectionString)
            .AddInterceptors(
                provider.GetRequiredService<AuditInterceptor>(),
                provider.GetRequiredService<AppendOnlyGuard>(),
                provider.GetRequiredService<ServiceDirectoryGuard>(),
                provider.GetRequiredService<ClosedShiftGuard>(),
                provider.GetRequiredService<ClosedStockCountGuard>());
    }
}
