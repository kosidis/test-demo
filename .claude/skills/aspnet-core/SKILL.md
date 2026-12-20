---
name: aspnet-core
description: Use when adding or changing an API controller, authentication/authorization policy, or the composition root in apps/api/src/CustomerService.Api — the request pipeline, auth scheme, and error-handling wiring this repo uses.
---

# ASP.NET Core in this repo

## Composition root

Everything is wired in `apps/api/src/CustomerService.Api/Program.cs`: service registrations (`AddScoped`/`AddSingleton`), authentication/authorization setup, middleware pipeline, health checks, and the top-level try/catch that logs a fatal host failure and returns exit code 1 (so a container's PID-1 process doesn't hang forever on an unhandled exception). `Program` is `partial` and exposed for `WebApplicationFactory<Program>` in integration tests — don't make it `sealed` or remove the `public partial class Program` declaration at the bottom.

## Auth

- Custom bearer-token scheme, not JWT: `SessionAuthenticationHandler` (`Auth/SessionAuthenticationHandler.cs`) reads the `Authorization: Bearer <token>` header, hashes the token (`AuthService.HashToken`, SHA-256), and looks it up via `IAuthService.FindSessionUserAsync`. Scheme name is `SessionAuthenticationHandler.SchemeName` ("Session").
- Policies are defined in `Auth/AuthPolicies.cs`: `SignedIn` (any authenticated user) and `AdminOnly` (`Role.Admin`). Every named policy automatically also requires `PasswordChangedRequirement` — use `AuthPolicies.AddNamedPolicy` to add a new one so that requirement isn't forgotten.
- Controllers apply policies with `[Authorize(Policy = AuthPolicies.AdminOnly)]` (see `CustomersController`). `[Authorize]` with no policy falls back to the default policy, which also requires `PasswordChangedRequirement`.

## Error handling

`Errors/GlobalExceptionHandler.cs` implements `IExceptionHandler` and is the single place exceptions become HTTP responses (`ProblemDetails`/`ValidationProblemDetails`). It never leaks an internal exception message for a 500 or a 401 — only domain-level messages (404/400/409) reach the client. Add a new mapped exception type to the `switch` there.

## Controllers

- `[ApiController]` + `[Route("api/<resource>")]` + `[Produces("application/json")]` at the class level (see `CustomersController`).
- Every action lists its possible responses with `[ProducesResponseType<T>(StatusCodes...)]`, including error shapes — follow this exhaustively for OpenAPI accuracy (`app.MapOpenApi()` is enabled in Development).
- Request/response DTOs live in `Contracts/*.cs` (e.g. `CustomerContracts.cs`, `AuthContracts.cs`) as records, separate from the `CustomerService.Application.Contracts` DTOs the service layer returns.

## Health checks

Three endpoints, all `AllowAnonymous`: `/health` (default), `/health/live` (no checks — liveness must never fail on a DB outage, or Kubernetes will restart pods during an outage instead of waiting it out), `/health/ready` (checks tagged `"ready"`, currently just the DB check added by `AddCustomerPersistence`).

## Verify

```
dotnet build apps/api/CustomerService.slnx
dotnet test apps/api/tests/CustomerService.UnitTests/CustomerService.UnitTests.csproj --filter "FullyQualifiedName~Controllers|FullyQualifiedName~Auth"
dotnet test apps/api/tests/CustomerService.IntegrationTests
```
