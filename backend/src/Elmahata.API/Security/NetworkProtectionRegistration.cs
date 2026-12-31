using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Elmahata.API.Errors;
using Elmahata.API.Health;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Security;

/// <summary>Protects the API from the network around it.</summary>
internal static class NetworkProtectionRegistration
{
    private const string KnownProxiesKey = "Proxy:KnownProxies";
    private const string RetryAfterHeader = "Retry-After";

    public static IServiceCollection AddNetworkProtection(this IServiceCollection services)
    {
        AddForwardedHeaders(services);
        AddCrossOriginRequests(services);
        AddRateLimits(services);
        services.AddSingleton<IdentityRequestLimiter>();

        return services;
    }

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<SecurityHeadersMiddleware>();

    // The address and scheme sent by a proxy are believed only when the proxy is listed.
    // Without a list they are ignored, because any client can send these headers.
    private static void AddForwardedHeaders(IServiceCollection services) =>
        services.AddOptions<ForwardedHeadersOptions>()
            .PostConfigure<IConfiguration>((options, configuration) =>
            {
                // This application owns the middleware and processes exactly one trusted hop.
                // The hosting auto-registration could otherwise run forwarding twice.
                if (configuration.GetValue<bool>("ForwardedHeaders_Enabled") ||
                    configuration.GetValue<bool>("ASPNETCORE_FORWARDEDHEADERS_ENABLED"))
                {
                    throw new OptionsValidationException(Options.DefaultName, typeof(ForwardedHeadersOptions),
                        ["Disable automatic forwarded headers and configure Proxy:KnownProxies instead."]);
                }

                var proxies = configuration.GetSection(KnownProxiesKey).Get<string[]>() ?? [];
                options.ForwardedHeaders = ForwardedHeaders.None;
                options.ForwardLimit = 1;
                options.KnownNetworks.Clear();
                options.KnownProxies.Clear();

                foreach (var proxy in proxies)
                {
                    if (!IPAddress.TryParse(proxy, out var address) ||
                        address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
                        address.IsIPv6Multicast)
                    {
                        throw new OptionsValidationException(Options.DefaultName, typeof(ForwardedHeadersOptions),
                            ["Proxy:KnownProxies requires explicit proxy IP addresses."]);
                    }
                    options.KnownProxies.Add(address);
                }

                if (options.KnownProxies.Count > 0)
                {
                    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                }
            })
            .ValidateOnStart();

    private static void AddCrossOriginRequests(IServiceCollection services)
    {
        services.AddOptions<CorsSettings>()
            .BindConfiguration(CorsSettings.SectionName)
            .Validate<IHostEnvironment>(
                (settings, environment) => settings.IsValid()
                    && (environment.IsDevelopment() || environment.IsEnvironment("Testing")
                        || settings.AllowedOrigins.All(origin => origin.StartsWith("https://", StringComparison.OrdinalIgnoreCase))),
                "Cors:AllowedOrigins requires exact origins without a path or credentials; deployed origins must use HTTPS.")
            .ValidateOnStart();

        services.AddCors();
        services.AddOptions<CorsOptions>()
            .Configure<IOptions<CorsSettings>>((cors, settings) => cors.AddDefaultPolicy(policy => policy
                .WithOrigins(settings.Value.AllowedOrigins)
                .WithHeaders("Accept", "Authorization", "Content-Type", "Idempotency-Key",
                    RefreshCookie.ClientTypeHeader, "X-Client-Version", CorrelationIdMiddleware.HeaderName, "X-Order-Grant")
                .WithMethods("GET", "HEAD", "POST", "PUT", "DELETE")
                // The website sends its refresh token in a cookie.
                .AllowCredentials()
                .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, RetryAfterHeader, "Content-Disposition")));
    }

    private static void AddRateLimits(IServiceCollection services)
    {
        services.AddOptions<RateLimitSettings>()
            .BindConfiguration(RateLimitSettings.SectionName)
            .Validate(settings => settings.IsValid(), "Every rate limit must be at least 1.")
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                context => PerAddress(context, settings => settings.GeneralPerMinute,
                    isHealthProbe: context.GetEndpoint()?.Metadata.GetMetadata<HealthProbeEndpoint>() is not null));
            options.AddPolicy(
                RateLimitPolicies.Login,
                context => PerAddress(context, settings => settings.LoginPerMinute));
            options.AddPolicy(
                RateLimitPolicies.Refresh,
                context => PerAddress(context, settings => settings.RefreshPerMinute));
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RejectAsync;
        });
    }

    private static RateLimitPartition<string> PerAddress(
        HttpContext context,
        Func<RateLimitSettings, int> limit,
        bool isHealthProbe = false)
    {
        var settings = context.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value;

        var address = context.Connection.RemoteIpAddress;
        if (address is { IsIPv4MappedToIPv6: true }) address = address.MapToIPv4();

        var partition = address?.ToString() ?? string.Empty;
        if (isHealthProbe)
        {
            partition = "health:" + partition;
        }

        return RateLimitPartition.GetFixedWindowLimiter(
            partition,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit(settings),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
    }

    private static async ValueTask RejectAsync(OnRejectedContext context, CancellationToken cancellationToken) =>
        await WriteRateLimitRejectionAsync(context.HttpContext, context.Lease);

    internal static Task WriteRateLimitRejectionAsync(HttpContext context, RateLimitLease lease)
    {
        var seconds = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
            ? Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)) : 1;
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers.CacheControl = "no-store";

        return ApiProblem.WriteAsync(
            context,
            StatusCodes.Status429TooManyRequests,
            ErrorCodes.TooManyRequests,
            "طلبات كثيرة جداً. انتظر قليلاً ثم حاول مرة أخرى.");
    }
}
