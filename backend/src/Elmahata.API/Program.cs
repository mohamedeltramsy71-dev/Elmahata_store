using Elmahata.API.Security;
using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddInfrastructure();
builder.Services.AddSingleton<ICurrentUser, AnonymousCurrentUser>();

var app = builder.Build();

app.MapControllers();

app.Run();

/// <summary>Public so that the integration tests can start the application.</summary>
public partial class Program
{
}
