using System.Text.Json.Serialization;
using Elmahata.API.Common;
using Elmahata.API.Errors;
using Elmahata.API.Logging;
using Elmahata.API.Security;
using Elmahata.API.Versioning;
using Elmahata.Application.Authentication;
using Elmahata.Infrastructure;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

var builder = WebApplication.CreateBuilder(args);
builder.AddApiLogging();

// Enums travel as names, which clients can read and which survive renumbering.
builder.Services
    .AddControllers(options => options.Conventions.Add(
        new RouteTokenTransformerConvention(new KebabCaseParameterTransformer())))
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddApiErrorHandling();
builder.Services.AddInfrastructure();
builder.Services.AddApiSecurity();
builder.Services.AddClientVersioning();
builder.Services.AddSingleton<UnknownUserPasswordHash>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProfileService>();

var app = builder.Build();

// On by default. The integration tests turn it off and seed their own database.
if (app.Configuration.GetValue("Seed:Enabled", true))
{
    var isDevelopment = app.Environment.IsDevelopment();

    // Production applies migrations during deployment, never on start.
    await app.Services.InitializeDatabaseAsync(
        applyMigrations: isDevelopment,
        requireOwner: !isDevelopment);
}

// The request is logged outside the error handling, so the entry has the final status.
app.UseCorrelationId();
app.UseRequestLogging();

// Every failure further down is answered in the same shape.
app.UseApiErrorHandling();

// Before authentication, so an old client is told to update rather than to sign in.
app.UseClientVersionGate();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

/// <summary>Public so that the integration tests can start the application.</summary>
public partial class Program
{
}
