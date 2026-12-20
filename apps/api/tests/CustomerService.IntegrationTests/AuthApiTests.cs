using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CustomerService.Api.Contracts;
using CustomerService.Application.Identity;
using CustomerService.Domain.Identity;
using CustomerService.Infrastructure.Data;
using CustomerService.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CustomerService.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuthApiTests(CustomerApiFactory factory) : IAsyncLifetime
{
    private const string Password = CustomerApiFactory.TestPassword;

    private readonly List<HttpClient> _clients = [];

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync()
    {
        _clients.ForEach(c => c.Dispose());
        return Task.CompletedTask;
    }

    private HttpClient Anonymous()
    {
        var client = factory.CreateClient();
        _clients.Add(client);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username = "admin", Role role = Role.Admin, bool pending = false)
    {
        var client = await factory.CreateSignedInClientAsync(username, role, pending);
        _clients.Add(client);
        return client;
    }

    // POST /api/auth/login

    [Fact]
    public async Task Login_ValidCredentials_Returns200WithToken()
    {
        await SignedInAsync("ada", Role.Viewer);

        var response = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("ada", Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(CustomerApiFactory.Json);
        Assert.False(string.IsNullOrWhiteSpace(login!.Token));
        Assert.Equal("ada", login.Username);
        Assert.Equal(Role.Viewer, login.Role);
        Assert.False(login.MustChangePassword);
    }

    [Fact]
    public async Task Login_MixedCaseUsername_Returns200()
    {
        await SignedInAsync("ada");

        var response = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("  AdA ", Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(CustomerApiFactory.Json);
        Assert.Equal("ada", login!.Username);
    }

    [Fact]
    public async Task Login_WrongPassword_And_UnknownUser_ReturnIdenticalBody()
    {
        await SignedInAsync("ada");
        var client = Anonymous();

        var wrongPassword = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ada", "nope"));
        var unknownUser = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ghost", "nope"));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        Assert.Equal("application/problem+json", wrongPassword.Content.Headers.ContentType?.MediaType);
        var wrongBody = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        var unknownBody = await unknownUser.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(wrongBody!.Title, unknownBody!.Title);
        Assert.Equal(wrongBody.Status, unknownBody.Status);
        Assert.Equal(wrongBody.Detail, unknownBody.Detail);
        Assert.Equal(
            await ReadWithoutTraceAsync(wrongPassword),
            await ReadWithoutTraceAsync(unknownUser));
    }

    // Trace ids differ per request, so compare the body with that member removed.
    private static async Task<string> ReadWithoutTraceAsync(HttpResponseMessage response)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        node.Remove("traceId");
        return node.ToJsonString();
    }

    // GET /api/auth/me

    [Fact]
    public async Task Me_WithToken_ReturnsRoleAndFlag()
    {
        var client = await SignedInAsync("ada", Role.Viewer, pending: true);

        var me = await client.GetFromJsonAsync<CurrentUserResponse>("/api/auth/me", CustomerApiFactory.Json);

        Assert.Equal(new CurrentUserResponse("ada", Role.Viewer, true), me);
    }

    // POST /api/auth/logout

    [Fact]
    public async Task Logout_ThenMe_Returns401()
    {
        var client = await SignedInAsync();

        var logout = await client.PostAsync("/api/auth/logout", null);
        var me = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    // POST /api/auth/change-password

    [Fact]
    public async Task ChangePassword_Valid_Returns204AndClearsFlag()
    {
        var client = await SignedInAsync("ada", Role.Viewer, pending: true);

        var response = await client.PostAsJsonAsync("/api/auth/change-password",
            new ChangePasswordRequest(Password, "Another-Password-2!"));
        var me = await client.GetFromJsonAsync<CurrentUserResponse>("/api/auth/me", CustomerApiFactory.Json);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(me!.MustChangePassword);
        var relogin = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("ada", "Another-Password-2!"));
        Assert.Equal(HttpStatusCode.OK, relogin.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_Valid_ExistingSessionStillWorks()
    {
        var client = await SignedInAsync();

        var change = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(Password, "Another-Password-2!"));
        var me = await client.GetAsync("/api/auth/me");
        var oldLogin = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", Password));
        var newLogin = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("admin", "Another-Password-2!"));

        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_SameAsCurrent_Returns400OnNewPassword()
    {
        var client = await SignedInAsync();

        var response = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(Password, Password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains(problem!.Errors.Keys, k => k.Equals("newPassword", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ChangePassword_WrongCurrent_Returns400OnCurrentPassword()
    {
        var client = await SignedInAsync();

        var response = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest("wrong", "Another-Password-2!"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains(problem!.Errors.Keys, k => k.Equals("currentPassword", StringComparison.OrdinalIgnoreCase));
    }

    // AUTH-0120, AUTH-0060, AUTH-0070

    [Fact]
    public async Task ChangePassword_FormerlyPending_CanThenCallCustomerEndpoints()
    {
        const string newPassword = "Another-Password-2!";
        var pending = await SignedInAsync("ada", Role.Viewer, pending: true);
        Assert.Equal(HttpStatusCode.Forbidden, (await pending.GetAsync("/api/customers")).StatusCode);

        var change = await pending.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(Password, newPassword));
        var login = await Anonymous().PostAsJsonAsync("/api/auth/login", new LoginRequest("ada", newPassword));
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>(CustomerApiFactory.Json))!.Token;
        var fresh = Anonymous();
        fresh.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fresh.GetAsync("/api/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pending.GetAsync("/api/customers")).StatusCode);
    }

    [Fact]
    public async Task Session_CreatedYearsAgo_StillAuthenticates()
    {
        var client = await SignedInAsync();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CustomerDbContext>();
            var old = DateTimeOffset.UtcNow.AddYears(-5);
            await db.Sessions.ExecuteUpdateAsync(s => s.SetProperty(x => x.Created, old));
        }

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task StoredPassword_IsHashNotPlaintext()
    {
        const string newPassword = "Another-Password-2!";
        var client = await SignedInAsync("ada");
        await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(Password, newPassword));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CustomerDbContext>();
        var passwords = scope.ServiceProvider.GetRequiredService<IPasswordCredentials>();
        var user = await db.Users.SingleAsync();

        Assert.NotEqual(Password, user.PasswordHash);
        Assert.NotEqual(newPassword, user.PasswordHash);
        Assert.DoesNotContain(newPassword, user.PasswordHash);
        Assert.True(passwords.Verify(user.PasswordHash, newPassword));
    }

    [Fact]
    public async Task Login_And_ChangePassword_NeverLogPasswords()
    {
        const string newPassword = "Another-Password-2!";
        const string wrongPassword = "Wrong-Password-3!";
        var logs = new CapturingLoggerProvider();
        using var logged = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddLogging(l => l.AddProvider(logs))));
        await SignedInAsync("ada");
        var client = logged.CreateClient();
        _clients.Add(client);

        var failed = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ada", wrongPassword));
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("ada", Password));
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>(CustomerApiFactory.Json))!.Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var change = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(Password, newPassword));

        Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.NotEmpty(logs.Messages);
        foreach (var password in new[] { Password, newPassword, wrongPassword })
        {
            Assert.DoesNotContain(logs.Messages, m => m.Contains(password, StringComparison.Ordinal));
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(System.Collections.Concurrent.ConcurrentQueue<string> sink) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var text = formatter(state, exception) + " " + state;
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    text += " " + string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}"));
                }

                sink.Enqueue(text + " " + exception);
            }
        }
    }

    // Protected customer endpoints

    [Theory]
    [InlineData("GET", "/api/customers")]
    [InlineData("GET", "/api/customers/00000000-0000-0000-0000-000000000001")]
    [InlineData("POST", "/api/customers")]
    [InlineData("PUT", "/api/customers/00000000-0000-0000-0000-000000000001")]
    [InlineData("DELETE", "/api/customers/00000000-0000-0000-0000-000000000001")]
    public async Task Customers_NoToken_Returns401(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PUT")
        {
            request.Content = JsonContent.Create(new CreateCustomerRequest("Jane", "Doe", "jane@example.com", null, null));
        }

        var response = await Anonymous().SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("Bearer")]
    [InlineData("Bearer ")]
    [InlineData("Basic abc")]
    [InlineData("Bearer not-a-real-token")]
    public async Task Customers_MalformedBearer_Returns401(string header)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/customers");
        request.Headers.TryAddWithoutValidation("Authorization", header);

        var response = await Anonymous().SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customers_LowercaseBearerScheme_Returns200()
    {
        var signedIn = await SignedInAsync();
        var token = signedIn.DefaultRequestHeaders.Authorization!.Parameter;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/customers");
        request.Headers.TryAddWithoutValidation("Authorization", $"bearer {token}");

        var response = await Anonymous().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Customers_PendingUser_Returns403()
    {
        var client = await SignedInAsync("ada", Role.Viewer, pending: true);

        var response = await client.GetAsync("/api/customers");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminOnlyEndpoint_PendingAdmin_Returns403()
    {
        var client = await SignedInAsync("boss", Role.Admin, pending: true);

        var response = await client.GetAsync("/test/admin-only");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AdminOnlyEndpoint_SettledAdmin_Returns200AndViewer403()
    {
        var admin = await SignedInAsync("boss", Role.Admin);
        var viewer = await SignedInAsync("ada", Role.Viewer);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/test/admin-only")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/test/admin-only")).StatusCode);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpoints_NoToken_Return200(string path)
    {
        var response = await Anonymous().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
