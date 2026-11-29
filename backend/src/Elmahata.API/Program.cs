using Elmahata.API.Security;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Authentication;
using Elmahata.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddInfrastructure();
builder.Services.AddSingleton<ICurrentUser, AnonymousCurrentUser>();
builder.Services.AddSingleton<UnknownUserPasswordHash>();
builder.Services.AddScoped<AuthService>();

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

app.MapControllers();

app.Run();

/// <summary>Public so that the integration tests can start the application.</summary>
public partial class Program
{
}
