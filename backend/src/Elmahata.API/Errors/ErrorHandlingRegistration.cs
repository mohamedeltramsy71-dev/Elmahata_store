using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Errors;

internal static class ErrorHandlingRegistration
{
    /// <summary>Call after the controllers are added, so that these settings win.</summary>
    public static IServiceCollection AddApiErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.InvalidModelStateResponseFactory = ValidationResponses.Create;

            // Empty error results get their body from the status code pages instead.
            options.SuppressMapClientErrors = true;
        });

        return services;
    }

    /// <summary>Comes first, so that everything after it knows the id.</summary>
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>();

    public static IApplicationBuilder UseApiErrorHandling(this IApplicationBuilder app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages(StatusCodeProblems.WriteAsync);

        return app;
    }
}
