using System.Text.Json.Serialization;
using CustomerService.Api.Auth;
using CustomerService.Api.Errors;
using CustomerService.Application.Identity;
using CustomerService.Application.Services;
using CustomerService.Domain.Identity;
using CustomerService.Infrastructure.Data;
using CustomerService.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using ApplicationCustomerService = CustomerService.Application.Services.CustomerService;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCustomerPersistence(ReadinessTag);
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<ISessionStore, SessionStore>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<DefaultAdminSeeder>();
builder.Services.AddSingleton<IPasswordCredentials, PasswordCredentials>();
builder.Services.AddScoped<ICustomerService, ApplicationCustomerService>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization(AuthPolicies.Configure);
builder.Services.AddSingleton<IAuthorizationHandler, PasswordChangedHandler>();

builder.Services.AddControllers()
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();

// Disposed on exit so the console logger flushes the failure below before the process ends.
await using var app = builder.Build();

// Fail fast with exit code 1 instead of letting the exception go unhandled: as PID 1 in a
// container the runtime's abort is ignored and the process hangs until something kills it.
try
{
    if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
    {
        await app.Services.MigrateDatabaseAsync();
        await SeedDefaultAdminAsync(app.Services);
    }

    app.UseExceptionHandler();
    app.UseStatusCodePages();
    app.UseAuthentication();
    app.UseAuthorization();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
    }

    app.MapControllers();
    app.MapHealthChecks("/health").AllowAnonymous();
    // Liveness runs no checks, so a database outage never makes Kubernetes restart the pod.
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadinessTag) }).AllowAnonymous();

    await app.RunAsync();
    return 0;
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    app.Logger.LogCritical(exception, "Host terminated unexpectedly");
    return 1;
}

// Exposed so WebApplicationFactory<Program> can reach it from the integration tests.
public partial class Program
{
    private const string ReadinessTag = "ready";

    private static async Task SeedDefaultAdminAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DefaultAdminSeeder>().SeedAsync(CancellationToken.None);
    }
}
