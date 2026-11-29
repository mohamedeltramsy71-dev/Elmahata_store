using System.Globalization;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Elmahata.API.Logging;

internal static class LoggingRegistration
{
    private const string FileName = "elmahata-.json";
    private const long BytesPerMegabyte = 1024 * 1024;

    /// <summary>Writes the log to the console as text and to one JSON file a day.</summary>
    public static WebApplicationBuilder AddApiLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<LogSettings>()
            .BindConfiguration(LogSettings.SectionName)
            .Validate(
                settings => settings.IsValid(),
                "Logs needs a folder, and a retention and a file size of at least 1.");

        builder.Host.UseSerilog(
            (context, services, logger) => Configure(
                logger,
                services.GetRequiredService<IOptions<LogSettings>>().Value,
                context.HostingEnvironment.ContentRootPath),
            preserveStaticLogger: true);

        return builder;
    }

    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestLoggingMiddleware>();

    // The levels are fixed in code on purpose: the framework's informational entries
    // include query strings, which may carry secrets.
    private static void Configure(LoggerConfiguration logger, LogSettings settings, string contentRoot) =>
        logger
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
            .WriteTo.File(
                new RenderedCompactJsonFormatter(),
                Path.Combine(contentRoot, settings.Folder, FileName),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: settings.FileSizeLimitMb * BytesPerMegabyte,
                retainedFileCountLimit: null,
                retainedFileTimeLimit: TimeSpan.FromDays(settings.RetentionDays));
}
