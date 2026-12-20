using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CustomerService.Api.Contracts;
using CustomerService.Application.Contracts;
using CustomerService.Application.Errors;
using CustomerService.Application.Services;
using CustomerService.Domain;
using CustomerService.Domain.Identity;
using CustomerService.Infrastructure.Data;
using CustomerService.Infrastructure.Identity;
using CustomerService.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace CustomerService.IntegrationTests;

[Collection(ApiCollection.Name)]
public class CustomerOnboardingTests(CustomerApiFactory factory) : IAsyncLifetime
{
    private const string BaseUrl = "/api/customers";
    private const string AdminUsername = "onboarding-admin";
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await factory.ResetDatabaseAsync();
        _client = await factory.CreateSignedInClientAsync(AdminUsername);
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Onboarding_RejectionCorrectionAndApproval_PersistsBothDecisions()
    {
        var registered = await RegisterAsync();
        Assert.Equal("Draft", registered.Status);

        var url = $"{BaseUrl}/{registered.Id}";
        var approvalBeforeSubmission = await _client.PostAsJsonAsync($"{url}/approve", new ApproveCustomerRequest(registered.Revision));
        Assert.Equal(HttpStatusCode.Conflict, approvalBeforeSubmission.StatusCode);

        var submitted = await SubmitAsync(registered.Id);
        Assert.Equal("PendingReview", submitted.Status);
        var corrected = new UpdateCustomerRequest("Janet", "Doe", registered.Email, null, null);
        var changeWhilePending = await _client.PutAsJsonAsync(url, corrected);
        Assert.Equal(HttpStatusCode.Conflict, changeWhilePending.StatusCode);
        var problem = await changeWhilePending.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("urn:customer-service:customer-conflict", problem!.Type);

        var missingReason = await _client.PostAsJsonAsync($"{url}/reject", new RejectCustomerRequest(submitted.Revision, " "));
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
        var rejected = await ReadCustomerAsync(await _client.PostAsJsonAsync(
            $"{url}/reject", new RejectCustomerRequest(submitted.Revision, " Correct the name ")));
        Assert.Equal("Draft", rejected.Status);

        await ReadCustomerAsync(await _client.PutAsJsonAsync(url, corrected));
        var resubmitted = await SubmitAsync(registered.Id);
        var staleApproval = await _client.PostAsJsonAsync($"{url}/approve", new ApproveCustomerRequest(submitted.Revision));
        Assert.Equal(HttpStatusCode.Conflict, staleApproval.StatusCode);

        var approved = await ReadCustomerAsync(await _client.PostAsJsonAsync(
            $"{url}/approve", new ApproveCustomerRequest(resubmitted.Revision)));
        Assert.Equal("Active", approved.Status);
        Assert.Equal("Janet", approved.FirstName);
        Assert.Equal(approved, await _client.GetFromJsonAsync<CustomerResponse>(url));

        var history = await _client.GetFromJsonAsync<CustomerReviewResponse[]>($"{url}/reviews");
        Assert.Collection(history!,
            first =>
            {
                Assert.Equal("Rejected", first.Outcome);
                Assert.Equal(submitted.Revision, first.SubmittedRevision);
                Assert.Equal("Correct the name", first.Reason);
                Assert.Equal(AdminUsername, first.Reviewer);
            },
            second =>
            {
                Assert.Equal("Approved", second.Outcome);
                Assert.Equal(resubmitted.Revision, second.SubmittedRevision);
                Assert.Null(second.Reason);
                Assert.Equal(AdminUsername, second.Reviewer);
                Assert.Equal(TimeSpan.Zero, second.Decided.Offset);
            });
    }

    [Fact]
    public async Task OnboardingEndpoints_RequireAdminWithChangedPassword()
    {
        var registered = await RegisterAsync();
        var submitted = await SubmitAsync(registered.Id);
        using var anonymous = factory.CreateClient();
        using var invalid = factory.CreateClient();
        invalid.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "unknown-session");
        using var viewer = await factory.CreateSignedInClientAsync("viewer", Role.Viewer);
        using var pendingAdmin = await factory.CreateSignedInClientAsync("pending-admin", Role.Admin, mustChangePassword: true);
        var url = $"{BaseUrl}/{registered.Id}";
        foreach (var (client, status) in new[]
        {
            (anonymous, HttpStatusCode.Unauthorized),
            (invalid, HttpStatusCode.Unauthorized),
            (viewer, HttpStatusCode.Forbidden),
            (pendingAdmin, HttpStatusCode.Forbidden)
        })
        {
            Assert.Equal(status, (await client.PostAsync($"{url}/submit-for-review", null)).StatusCode);
            Assert.Equal(status, (await client.PostAsJsonAsync($"{url}/approve", new ApproveCustomerRequest(submitted.Revision))).StatusCode);
            Assert.Equal(status, (await client.PostAsJsonAsync($"{url}/reject", new RejectCustomerRequest(submitted.Revision, "Wrong name"))).StatusCode);
            Assert.Equal(status, (await client.GetAsync($"{url}/reviews")).StatusCode);
        }

        Assert.Equal(submitted, await _client.GetFromJsonAsync<CustomerResponse>(url));
    }

    [Fact]
    public async Task ReviewDecisions_CompetingWrites_CommitOnlyOneDecision()
    {
        var registered = await RegisterAsync();
        var submitted = await SubmitAsync(registered.Id);
        await using var firstScope = factory.Services.CreateAsyncScope();
        await using var secondScope = factory.Services.CreateAsyncScope();
        var firstRepository = firstScope.ServiceProvider.GetRequiredService<ICustomerRepository>();
        var secondRepository = secondScope.ServiceProvider.GetRequiredService<ICustomerRepository>();
        var first = await firstRepository.GetByIdAsync(submitted.Id, CancellationToken.None);
        var second = await secondRepository.GetByIdAsync(submitted.Id, CancellationToken.None);

        first!.Approve(submitted.Revision, "first-reviewer", DateTimeOffset.UtcNow);
        second!.Reject(submitted.Revision, "second-reviewer", "Wrong name", DateTimeOffset.UtcNow);
        await firstRepository.UpdateAsync(first, CancellationToken.None);
        await Assert.ThrowsAsync<CustomerConcurrencyException>(() => secondRepository.UpdateAsync(second, CancellationToken.None));

        await using var verifyScope = factory.Services.CreateAsyncScope();
        var repository = verifyScope.ServiceProvider.GetRequiredService<ICustomerRepository>();
        var queries = verifyScope.ServiceProvider.GetRequiredService<ICustomerQueries>();
        var stored = await repository.GetByIdAsync(submitted.Id, CancellationToken.None);
        var history = await queries.GetReviewHistoryAsync(submitted.Id, CancellationToken.None);
        Assert.Equal(CustomerStatus.Active, stored!.Status);
        Assert.Equal("Approved", Assert.Single(history!).Outcome);
    }

    [SqlServerFact]
    public async Task MigrateAsync_ExistingDatabase_PreservesUtcTimestampsAcrossAllTables()
    {
        await using var database = CreateMigrationTestDatabase();
        try
        {
            await database.Database.MigrateAsync("20261116163212_AddUsersAndSessions");
            var id = Guid.NewGuid();
            // Matches the previous datetime2 schema, which stored UTC values without an offset.
            var createdAt = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc).AddTicks(1234567);
            var updatedAt = createdAt.AddMinutes(15);
            var decidedAt = updatedAt.AddMinutes(30);
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Customers (Id, FirstName, LastName, Email, CreatedAtUtc, UpdatedAtUtc)
                VALUES ({id}, {"Jane"}, {"Doe"}, {"legacy@example.com"}, {createdAt}, {updatedAt})
                """);
            const string legacyPassword = "legacy-test-password";
            var legacyHash = new PasswordHasher<string>().HashPassword("legacy", legacyPassword);
            var tokenHash = new string('a', 64);
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Users (Username, PasswordHash, Role, MustChangePassword, CreatedAtUtc)
                VALUES ({"legacy"}, {legacyHash}, {"Admin"}, {false}, {createdAt});
                INSERT INTO Sessions (TokenHash, UserId, CreatedAtUtc)
                SELECT {tokenHash}, Id, {updatedAt} FROM Users WHERE Username = {"legacy"};
                """);

            await database.Database.MigrateAsync("20261118212825_AddCustomerOnboarding");
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO CustomerReviews (CustomerId, SubmittedRevision, Reviewer, Outcome, DecidedAtUtc)
                VALUES ({id}, {1L}, {"legacy"}, {(int)ReviewOutcome.Approved}, {decidedAt})
                """);
            await database.Database.MigrateAsync();

            var existing = await database.Customers.SingleAsync();
            Assert.Equal(id, existing.Id);
            Assert.Equal(CustomerStatus.Active, existing.Status);
            Assert.Equal(1, existing.Revision);
            AssertLegacyUtcTimestamp(createdAt, existing.Created);
            AssertLegacyUtcTimestamp(updatedAt, existing.Updated);
            AssertLegacyUtcTimestamp(decidedAt, (await database.Set<CustomerReview>().SingleAsync()).Decided);
            var account = await database.Users.SingleAsync();
            AssertLegacyUtcTimestamp(createdAt, account.Created);
            Assert.True(new PasswordCredentials().Verify(account.PasswordHash, legacyPassword));
            AssertLegacyUtcTimestamp(updatedAt, (await database.Sessions.SingleAsync()).Created);
            var session = await new SessionStore(database).FindAsync(tokenHash, CancellationToken.None);
            Assert.Equal(account.Id, session!.Id);
            Assert.Equal(Role.Admin, session.Role);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task MigrateAsync_OnboardingAlreadyApplied_AddsPendingIdentityMigration()
    {
        await using var database = CreateMigrationTestDatabase();
        const string identityMigration = "20261116163212_AddUsersAndSessions";
        try
        {
            await database.Database.MigrateAsync("20261118212825_AddCustomerOnboarding");
            // Recreate the pre-rebase onboarding schema and migration history in this test database.
            await database.Database.ExecuteSqlRawAsync("DROP TABLE [Sessions]; DROP TABLE [Users];");
            var history = database.GetService<IHistoryRepository>();
            await database.Database.ExecuteSqlRawAsync(history.GetDeleteScript(identityMigration));

            var id = Guid.NewGuid();
            var createdAt = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);
            await database.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Customers (Id, FirstName, LastName, Email, CreatedAtUtc, UpdatedAtUtc, Status, Revision)
                VALUES ({id}, {"Jane"}, {"Doe"}, {"legacy@example.com"}, {createdAt}, {createdAt}, {(int)CustomerStatus.Draft}, {1L})
                """);
            await database.Database.MigrateAsync();

            Assert.Contains(identityMigration, await database.Database.GetAppliedMigrationsAsync());
            Assert.False(await database.Users.AnyAsync());
            var customer = await database.Customers.SingleAsync();
            Assert.Equal(CustomerStatus.Draft, customer.Status);
            AssertLegacyUtcTimestamp(createdAt, customer.Created);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public async Task Register_SqlServerUniqueIndexViolation_ReturnsApplicationConflict()
    {
        var registered = await RegisterAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ICustomerRepository>();
        var duplicate = Customer.Register("Janet", "Doe", new EmailAddress(registered.Email), null, null, DateTimeOffset.UtcNow);

        var conflict = await Assert.ThrowsAsync<ConflictException>(() => repository.AddAsync(duplicate, CancellationToken.None));

        Assert.Contains("already exists", conflict.Message);
    }

    private async Task<CustomerResponse> RegisterAsync() =>
        await ReadCustomerAsync(await _client.PostAsJsonAsync(BaseUrl,
            new CreateCustomerRequest("Jane", "Doe", "jane@example.com", null, null)));

    private async Task<CustomerResponse> SubmitAsync(Guid id) =>
        await ReadCustomerAsync(await _client.PostAsync($"{BaseUrl}/{id}/submit-for-review", null));

    private static async Task<CustomerResponse> ReadCustomerAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CustomerResponse>())!;
    }

    private static void AssertLegacyUtcTimestamp(DateTime expected, DateTimeOffset actual)
    {
        Assert.Equal(new DateTimeOffset(expected, TimeSpan.Zero), actual);
        Assert.Equal(TimeSpan.Zero, actual.Offset);
    }

    private CustomerDbContext CreateMigrationTestDatabase()
    {
        using var scope = factory.Services.CreateScope();
        var fixtureDatabase = scope.ServiceProvider.GetRequiredService<CustomerDbContext>().Database;
        var connection = new SqlConnectionStringBuilder(fixtureDatabase.GetConnectionString())
        {
            InitialCatalog = $"CustomerOnboarding_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<CustomerDbContext>().UseSqlServer(connection.ConnectionString).Options;
        return new CustomerDbContext(options);
    }

    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.Equals(Environment.GetEnvironmentVariable("INTEGRATION_TEST_DB"), "sqlite", StringComparison.OrdinalIgnoreCase))
            {
                Skip = "Requires SQL Server.";
            }
        }
    }
}
