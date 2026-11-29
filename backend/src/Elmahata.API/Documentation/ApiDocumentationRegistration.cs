using Elmahata.API.Versioning;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace Elmahata.API.Documentation;

/// <summary>Swagger, which only developers get.</summary>
internal static class ApiDocumentationRegistration
{
    public const string PathPrefix = "/swagger";

    private const string DocumentName = "v1";
    private const string Title = "Elmahata API";
    private const string BearerScheme = "bearer";

    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) =>
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc(DocumentName, new OpenApiInfo { Title = Title, Version = DocumentName });
            options.AddSecurityDefinition(BearerScheme, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = BearerScheme,
                BearerFormat = "JWT",
                Description = "الصق الـ access token وحده.",
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(BearerScheme, document)] = [],
            });
        });

    public static IApplicationBuilder UseApiDocumentation(this IApplicationBuilder app)
    {
        var version = app.ApplicationServices
            .GetRequiredService<IOptions<ClientVersionSettings>>().Value.MinClientVersion;

        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint($"{DocumentName}/swagger.json", Title);

            // The page is a client of the API, so it names a version that is accepted.
            options.UseRequestInterceptor(
                $"(request) => {{ request.headers['{ClientVersionGate.HeaderName}'] = '{version}'; return request; }}");
        });

        return app;
    }
}
