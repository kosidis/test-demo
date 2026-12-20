using CustomerService.Application.Identity;
using CustomerService.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CustomerService.Infrastructure.Identity;

// Creates the first Admin when the database has no users. The account must change its password at first sign-in.
public class DefaultAdminSeeder(
    IUserRepository users,
    IPasswordCredentials passwords,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<DefaultAdminSeeder> logger)
{
    private const string AdminUsername = "admin";

    public async Task SeedAsync(CancellationToken ct)
    {
        if (await users.AnyAsync(ct))
        {
            return;
        }

        var password = configuration["Seed:DefaultAdminPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Seed:DefaultAdminPassword must be set to create the default Admin.");
        }

        var admin = User.Register(AdminUsername, passwords.Hash(password), Role.Admin, mustChangePassword: true,
            timeProvider.GetUtcNow());

        try
        {
            await users.AddUserAsync(admin, ct);
        }
        catch (DbUpdateException)
        {
            // Another replica seeded first (unique index on Username): nothing left to do.
            // If there is still no user the failure is real, so rethrow it.
            if (await users.AnyAsync(ct))
            {
                return;
            }

            throw;
        }

        logger.LogInformation("{Event}", "DefaultAdminCreated");
    }
}
