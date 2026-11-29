using System.Text.Json.Serialization;
using Elmahata.API.Security;
using Elmahata.Application.Authentication;
using Elmahata.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Enums travel as names, which clients can read and which survive renumbering.
builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddInfrastructure();
builder.Services.AddApiSecurity();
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

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

/// <summary>Public so that the integration tests can start the application.</summary>
public partial class Program
{
}
