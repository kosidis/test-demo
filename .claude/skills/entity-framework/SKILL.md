---
name: entity-framework
description: Use when changing the EF Core model, adding a migration, or touching repository/persistence code in apps/api/src/CustomerService.Infrastructure/Data — the dotnet-ef commands, model-mapping conventions, and concurrency handling this repo relies on.
---

# Entity Framework Core in this repo

Provider: `Microsoft.EntityFrameworkCore.SqlServer` 10.0.14. `CustomerDbContext` (`apps/api/src/CustomerService.Infrastructure/Data/CustomerDbContext.cs`) maps three tables: `Customers`, `Users`, `Sessions`, plus `CustomerReviews` as an owned collection on `Customer`.

## Commands (run `dotnet tool restore` once first — `dotnet-ef` is pinned in `dotnet-tools.json`)

```
# Add a migration after changing OnModelCreating or an entity
dotnet ef migrations add <Name> \
  --project apps/api/src/CustomerService.Infrastructure \
  --startup-project apps/api/src/CustomerService.Api

# Apply migrations to the configured database
dotnet ef database update \
  --project apps/api/src/CustomerService.Infrastructure \
  --startup-project apps/api/src/CustomerService.Api

# Roll back to an earlier migration, then delete the newer migration files
dotnet ef database update <PreviousMigrationName> --project ... --startup-project ...
dotnet ef migrations remove --project apps/api/src/CustomerService.Infrastructure --startup-project apps/api/src/CustomerService.Api
```

Migrations live in `apps/api/src/CustomerService.Infrastructure/Data/Migrations/`, named `<timestamp>_<Name>.cs` with a paired `.Designer.cs`, plus `CustomerDbContextModelSnapshot.cs`. Both the coverage gate and the Stryker config exclude this folder — never hand-edit a migration that may already be applied somewhere; add a new one instead.

Startup can also apply migrations automatically: set `Database:ApplyMigrationsOnStartup=true` and `Program.cs` calls `MigrateDatabaseAsync` (in `CustomerPersistence.cs`), which retries on SQL error 1801 ("database already being created") so multiple replicas booting at once don't race.

## Model-mapping conventions (`OnModelCreating`)

- Explicit `ToTable`, `HasMaxLength`, `IsRequired` for every string column — don't rely on convention-based lengths.
- `DateTimeOffset` columns go through the shared `WriteAsUtc` `ValueConverter` so everything is normalized to UTC on write.
- Optimistic concurrency uses a domain `Revision` counter marked `.IsConcurrencyToken()`, not EF's own rowversion column — see the `entity-concurrency` note in the `add-api-endpoint` skill for how `CustomerRepository.SaveAsync` turns a concurrency conflict into `CustomerConcurrencyException`.
- `CustomerReview` is an owned collection reached only through `Customer.Reviews` (backed by a private `_reviews` list); map new child collections the same way (`HasMany(...).WithOne().HasForeignKey(...)`, `Navigation(...).UsePropertyAccessMode(PropertyAccessMode.Field)`) rather than exposing a public settable list.

## Repository pattern

One repository class can implement two interfaces at once — `CustomerRepository` implements both `ICustomerRepository` (command side, declared in `CustomerService.Domain`) and `ICustomerQueries` (read/paging side, declared in `CustomerService.Application`). Register both as separate DI entries pointing at the same scoped instance (see `AddCustomerPersistence` in `CustomerPersistence.cs`) rather than creating two repository classes.

`SaveAsync` in `CustomerRepository` is the one place that translates `DbUpdateConcurrencyException`/`DbUpdateException` (duplicate email, SQL error 2601/2627) into domain exceptions — route new persistence error handling through the same pattern instead of catching EF exceptions in the service layer.

## Testing

Unit tests (`CustomerService.UnitTests/Data/*`) and the sqlite path of integration tests use `Microsoft.EntityFrameworkCore.Sqlite`; full integration tests use a real SQL Server container via Testcontainers. See the `entity-framework`/`dotnet` skills' verify commands for how to run each.
