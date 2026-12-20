---
name: add-api-endpoint
description: Use when adding a new customer-service API endpoint or changing the behaviour of an existing one — the Domain → Application → Infrastructure → Api recipe this repo's Clean Architecture layering requires.
---

# Adding or editing an API endpoint

`apps/api` follows a strict one-directional Clean/Onion architecture:

```
CustomerService.Domain  (no dependencies)
        ^
CustomerService.Application  (depends on Domain)
        ^
CustomerService.Infrastructure  (depends on Application + Domain)
        ^
CustomerService.Api  (depends on everything)
```

Never add a reference pointing the other way (e.g. Domain must never depend on Application). Touch layers top-down when adding something new.

## Add a new endpoint

1. **Domain** (`apps/api/src/CustomerService.Domain/`) — if the change needs new entity behaviour or a new invariant, add a method to the aggregate (e.g. `Customer.cs`) rather than a public setter, and a new exception type in `CustomerExceptions.cs` if an invalid transition needs a distinct error.
2. **Application** (`apps/api/src/CustomerService.Application/Services/` or `/Identity/`) — add the method to the relevant interface (`ICustomerService`, `IAuthService`, ...) and its implementation, calling the domain method and persisting via the repository interface.
3. **Infrastructure** (`apps/api/src/CustomerService.Infrastructure/Data/`) — only if persistence shape changes: update `CustomerRepository`/`CustomerDbContext.OnModelCreating`, then add an EF migration (see the `entity-framework` skill).
4. **Api** (`apps/api/src/CustomerService.Api/Controllers/`) — add the controller action:
   - Define request/response records in `Contracts/*.cs`.
   - Apply `[Authorize(Policy = AuthPolicies.AdminOnly)]` or `SignedIn` as needed (see the `aspnet-core` skill).
   - Declare every possible `[ProducesResponseType<T>(...)]`, success and error alike.
5. **Tests**:
   - Unit: `apps/api/tests/CustomerService.UnitTests/Services/` (mock the repository with Moq) and `/Controllers/` (mock the service).
   - Integration: `apps/api/tests/CustomerService.IntegrationTests/`, using `CustomerApiFactory.CreateSignedInClientAsync()` for an authenticated `HttpClient`.
6. **Verify**: `dotnet test apps/api/tests/CustomerService.UnitTests` and `...IntegrationTests` (or `INTEGRATION_TEST_DB=sqlite dotnet test ...IntegrationTests` without Docker).

## Edit an existing endpoint

Work the same four layers, but before changing a shared piece, check who else depends on it:

- Changing a `Contracts/*.cs` DTO shape — grep for every controller and test that constructs/reads it; `CustomerContracts.cs`/`AuthContracts.cs` are consumed by both production code and tests.
- Changing a service interface method signature (e.g. `ICustomerService`) — update every implementation and every Moq setup in `CustomerService.UnitTests/Services/CustomerServiceTests.cs`.
- Changing persistence behaviour in `CustomerRepository` — check `CustomerRepositoryTests.cs` and whether a migration is needed.
- If the endpoint is consumed by `apps/web` or `apps/android`, update the corresponding client call too (`apps/web/src/lib/api/*.ts` or the Android `data/net/` Retrofit interfaces) — this repo has no shared contract/codegen between the API and its clients, so a contract change must be applied by hand on both sides.

## Concurrency note

`Customer.Revision` is an optimistic-concurrency token. Endpoints that mutate a customer after a client fetched it (e.g. `approve`/`reject`) accept the client's last-seen revision and the service layer (`CustomerService.cs`) checks it before applying the change — follow this pattern for new state-changing actions rather than last-write-wins.
