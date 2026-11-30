using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Elmahata.API.Errors;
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

        return services;
    }

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.UseMiddleware<SecurityHeadersMiddleware>();

    // The address and scheme sent by a proxy are believed only when the proxy is listed.
    // Without a list they are ignored, because any client can send these headers.
    private static void AddForwardedHeaders(IServiceCollection services) =>
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                var proxies = configuration.GetSection(KnownProxiesKey).Get<string[]>() ?? [];

                if (proxies.Length == 0)
                {
                    return;
                }

                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownNetworks.Clear();
                options.KnownProxies.Clear();

                foreach (var proxy in proxies)
                {
                    options.KnownProxies.Add(IPAddress.Parse(proxy));
                }
            });

    private static void AddCrossOriginRequests(IServiceCollection services)
    {
        services.AddOptions<CorsSettings>()
            .BindConfiguration(CorsSettings.SectionName)
            .Validate(
                settings => settings.IsValid(),
                "Cors:AllowedOrigins takes addresses such as https://shop.example, without a path.")
            .ValidateOnStart();

        services.AddCors();
        services.AddOptions<CorsOptions>()
            .Configure<IOptions<CorsSettings>>((cors, settings) => cors.AddDefaultPolicy(policy => policy
                .WithOrigins(settings.Value.AllowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                // The website sends its refresh token in a cookie.
                .AllowCredentials()
                .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, RetryAfterHeader)));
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
                context => PerAddress(context, settings => settings.GeneralPerMinute));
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
        Func<RateLimitSettings, int> limit)
    {
        var settings = context.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value;

        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit(settings),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
    }

    private static async ValueTask RejectAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        await ApiProblem.WriteAsync(
            context.HttpContext,
            StatusCodes.Status429TooManyRequests,
            ErrorCodes.TooManyRequests,
            "طلبات كثيرة جداً. انتظر قليلاً ثم حاول مرة أخرى.");
    }
}
