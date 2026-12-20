using CustomerService.Application.Services;
using CustomerService.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CustomerService.Infrastructure.Data;

public static class CustomerPersistence
{
    private const int SqlErrorDatabaseAlreadyExists = 1801;
    private const int MaxMigrationAttempts = 5;

    public static IServiceCollection AddCustomerPersistence(this IServiceCollection services, string readinessTag)
    {
        services.AddDbContext<CustomerDbContext>((provider, options) =>
            options.UseSqlServer(
                provider.GetRequiredService<IConfiguration>().GetConnectionString("CustomerDb"),
                sql => sql.EnableRetryOnFailure()));
        services.AddScoped<CustomerRepository>();
        services.AddScoped<ICustomerRepository>(provider => provider.GetRequiredService<CustomerRepository>());
        services.AddScoped<ICustomerQueries>(provider => provider.GetRequiredService<CustomerRepository>());
        services.AddHealthChecks().AddDbContextCheck<CustomerDbContext>("database", tags: [readinessTag]);
        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<CustomerDbContext>().Database;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await database.MigrateAsync();
                return;
            }
            catch (SqlException exception) when (
                exception.Number == SqlErrorDatabaseAlreadyExists && attempt < MaxMigrationAttempts)
            {
                // Another replica is creating the database. EF's migration lock lives inside the
                // database, so wait for creation to finish before retrying.
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
            }
        }
    }
}
