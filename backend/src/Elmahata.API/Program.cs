using System.Text.Json.Serialization;
using Elmahata.API.Activity;
using Elmahata.API.Branches;
using Elmahata.API.Catalog;
using Elmahata.API.Common;
using Elmahata.API.Dates;
using Elmahata.API.Documentation;
using Elmahata.API.Errors;
using Elmahata.API.Health;
using Elmahata.API.Idempotency;
using Elmahata.API.Logging;
using Elmahata.API.Payments;
using Elmahata.API.Printing;
using Elmahata.API.Purchasing;
using Elmahata.API.Sales;
using Elmahata.API.Security;
using Elmahata.API.Settings;
using Elmahata.API.Shifts;
using Elmahata.API.Stock;
using Elmahata.API.Suppliers;
using Elmahata.API.Users;
using Elmahata.API.Versioning;
using Elmahata.Application.Authentication;
using Elmahata.Application.Promotions;
using Elmahata.Application.ServiceProviders;
using Elmahata.Application.Shipping;
using Elmahata.Application.WebStore;
using Elmahata.Infrastructure;
using Elmahata.Infrastructure.Security;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);
builder.AddApiLogging();

// The server does not name itself in its responses.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Enums travel as names, which clients can read and which survive renumbering.
builder.Services
    .AddControllers(options => options.Conventions.Add(
        new RouteTokenTransformerConvention(new KebabCaseParameterTransformer())))
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        // Explicit encoder: MVC responses and idempotent replay must both escape HTML-sensitive characters.
        options.JsonSerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Default;
    })
    .AddUtcDates();
// Apply the same transport encoding outside MVC (e.g. middleware errors).
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Default);
builder.Services.AddApiErrorHandling();
var requireVerifiedSqlTransport = !builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing");
builder.Services.AddInfrastructure(requireVerifiedSqlTransport);
builder.Services.AddApiSecurity();
builder.Services.AddClientVersioning();
builder.Services.AddNetworkProtection();
builder.Services.AddApiHealth();
builder.Services.AddApiDocumentation();
builder.Services.AddIdempotency();
builder.Services.AddActivityLog();
builder.Services.AddUserManagement();
builder.Services.AddBranchManagement();
builder.Services.AddCatalog();
builder.Services.AddStock();
builder.Services.AddPaymentMethods();
builder.Services.AddSuppliers();
builder.Services.AddPurchasing();
builder.Services.AddSales();
builder.Services.AddScoped<ShippingRateService>();
builder.Services.AddScoped<ShippingQuoteService>();
builder.Services.AddScoped<SaleShipmentWriter>();
builder.Services.AddScoped<ShippingOrderLocks>();
builder.Services.AddScoped<ShippingDispatchService>();
builder.Services.AddScoped<ShippingDeliveryService>();
builder.Services.AddScoped<ShippingRefusalService>();
builder.Services.AddScoped<ShippingReturnInspectionService>();
builder.Services.AddScoped<CarrierEventLedger>();
builder.Services.AddScoped<ShippingDirectory>();
builder.Services.AddScoped<ServiceDirectory>();
builder.Services.AddScoped<ServiceTopUps>();
builder.Services.AddScoped<ServiceDays>();
builder.Services.AddScoped<ServiceReportReader>();
builder.Services.AddScoped<CarrierStatementReader>();
builder.Services.AddScoped<ShippingReportReader>();
builder.Services.AddScoped<CarrierSettlementService>();
builder.Services.AddScoped<CampaignCatalog>();
builder.Services.AddScoped<PromotionCampaignService>();
builder.Services.AddScoped<PromotionQuoteService>();
builder.Services.AddScoped<CouponAdministration>();
builder.Services.AddScoped<CouponLifecycle>();
builder.Services.AddScoped<WebCartPricing>();
builder.Services.AddScoped<WebOrderBenefits>();
builder.Services.AddScoped<WebStoreConfiguration>();
builder.Services.AddScoped<WebStoreIdentity>();
builder.Services.AddScoped<WebRequestReplay>();
builder.Services.AddScoped<CustomerAccounts>();
builder.Services.AddScoped<CustomerSessions>();
builder.Services.AddScoped<CustomerAddresses>();
builder.Services.AddScoped<WebDashboard>();
builder.Services.AddScoped<WebReportReader>();
builder.Services.AddScoped<WebStaffDirectory>();
builder.Services.AddScoped<WebCatalogScope>();
builder.Services.AddScoped<WebCatalogCategories>();
builder.Services.AddSingleton<Elmahata.API.Common.StoreCategoryCache>();
builder.Services.AddScoped<WebCatalogListings>();
builder.Services.AddScoped<WebCatalogDiscovery>();
builder.Services.AddScoped<WebCarts>();
builder.Services.AddScoped<WebCheckout>();
builder.Services.AddScoped<WebOrders>();
builder.Services.AddScoped<WebOrderLifecycle>();
builder.Services.AddScoped<WebOrderFulfillment>();
builder.Services.AddScoped<WebShipmentClosure>();
builder.Services.AddScoped<WebReturnStock>();
builder.Services.AddScoped<WebDeliveredReturns>();
builder.Services.AddScoped<WebOrderRepricing>();
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<Elmahata.API.Services.WebOrderExpiryWorker>();
}
builder.Services.AddScoped<WebFavorites>();
builder.Services.AddScoped<WebProductImages>();
builder.Services.AddScoped<IWebCatalogImageEncoder, Elmahata.Infrastructure.Exports.WebCatalogImageEncoder>();
builder.Services.AddScoped<WebPaymentProofMedia>();
builder.Services.AddScoped<WebPaymentProofs>();
builder.Services.AddScoped<WebReceiptPosting>();
builder.Services.AddScoped<WebRefundPosting>();
builder.Services.AddScoped<WebRefusalResolution>();
builder.AddProtectedKeyRing();
builder.Services.AddScoped<IWebReviewCodeProtection, WebReviewCodeProtection>();
builder.Services.AddScoped<WebReviewAccess>();
builder.Services.AddScoped<WebReviews>();
builder.Services.AddScoped<WebContent>();
builder.Services.AddScoped<WebContact>();
builder.Services.AddHttpClient<IWebContactDelivery, WebContactDelivery>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(OutboundNetworkPolicy.CreateHandler)
    .RedactLoggedHeaders(_ => true);
builder.Services.AddScoped<WebOrderPayments>();
builder.Services.AddScoped<IWebProofImageSanitizer, Elmahata.Infrastructure.Exports.WebProofImageSanitizer>();
builder.Services.AddHttpClient("GoogleIdentityMetadata", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
        client.MaxResponseContentBufferSize = GoogleMetadataRetriever.MaxDocumentBytes;
    })
    .ConfigurePrimaryHttpMessageHandler(OutboundNetworkPolicy.CreateHandler)
    .RedactLoggedHeaders(_ => true);
builder.Services.AddSingleton<ICustomerGoogleVerifier, GoogleCustomerVerifier>();
builder.Services.AddHttpClient<ICustomerProofDelivery, CustomerProofDelivery>(client =>
    client.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(OutboundNetworkPolicy.CreateHandler)
    .RedactLoggedHeaders(_ => true);
builder.Services.AddScoped<PromotionReportReader>();
builder.Services.AddShiftManagement();
builder.Services.AddPrintProfiles();
builder.Services.AddAppSettings();
builder.Services.AddSingleton<UnknownUserPasswordHash>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProfileService>();

var app = builder.Build();

// Resolve existing validators and check the final host configuration before seeding or I/O.
_ = app.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
_ = app.Services.GetRequiredService<IOptions<PiiEncryptionSettings>>().Value;
var configurationErrors = StartupConfigurationPolicy.GetErrors(app.Configuration, requireVerifiedSqlTransport);
if (configurationErrors.Count != 0)
{
    throw new OptionsValidationException("Startup", typeof(StartupConfigurationPolicy), configurationErrors);
}

// Resolve the final host key-ring configuration before seeding or other database I/O.
_ = app.Services.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();

// On by default. The integration tests turn it off and seed their own database.
if (app.Configuration.GetValue("Seed:Enabled", true))
{
    var isDevelopment = app.Environment.IsDevelopment();

    // Production applies migrations during deployment, never on start.
    await app.Services.InitializeDatabaseAsync(
        applyMigrations: isDevelopment,
        requireOwner: !isDevelopment);
}

// First, so that everything after it sees the address of the client rather than of a proxy.
app.UseForwardedHeaders();

// The request is logged outside the error handling, so the entry has the final status.
app.UseCorrelationId();
app.UseRequestLogging();
// Capture HSTS before the exception handler can clear response headers.
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
app.UseSecurityHeaders();

// Every failure further down is answered in the same shape.
app.UseApiErrorHandling();

// Development has the documentation, and lets the website and the cashier use plain HTTP.
if (app.Environment.IsDevelopment())
{
    app.UseApiDocumentation();
}
else
{
    app.UseHttpsRedirection();
    // Redirection can pass through when no HTTPS port can be discovered. The
    // deployed API must never run a controller over that insecure connection.
    // The in-process integration host intentionally permits synthetic HTTP.
    if (!app.Environment.IsEnvironment("Testing"))
    {
        app.Use(async (context, next) =>
        {
            if (!context.Request.IsHttps)
            {
                await ApiProblem.WriteAsync(context, StatusCodes.Status400BadRequest,
                    "https_required", "HTTPS is required.");
                return;
            }
            await next(context);
        });
    }
}

// Before the checks below, so a browser can read their answers and its preflight passes.
app.UseCors();
app.UseRateLimiter();
app.UseMiddleware<BrowserMutationOrigin>();

// Before authentication, so an old client is told to update rather than to sign in.
app.UseClientVersionGate();
app.UseAuthentication();
app.UseAuthorization();
// The early IP budget still applies. Valid account identities now share a second
// budget across addresses and sessions, before any controller business operation.
app.UseMiddleware<IdentityRateLimitMiddleware>();
app.MapControllers();
app.MapApiHealth();

app.Run();

/// <summary>Public so that the integration tests can start the application.</summary>
public partial class Program
{
}
