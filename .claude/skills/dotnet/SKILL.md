---
name: dotnet
description: Use when writing or changing C# code in apps/api (any of the four CustomerService.* projects) — the target framework, project layout, and the dotnet-ef/dotnet-stryker tool setup this repo relies on.
---

# .NET in this repo

## Target and layout

- .NET 10 (`<TargetFramework>net10.0</TargetFramework>`) everywhere, `Nullable` and `ImplicitUsings` both enabled.
- Solution: `apps/api/CustomerService.slnx`. Four projects under `apps/api/src/`:
  `CustomerService.Domain` → `CustomerService.Application` → `CustomerService.Infrastructure` → `CustomerService.Api`
  (arrow = "is depended on by"; see the `apps-api-layers` conventions in `CLAUDE.md` for the boundary rule — never add a `ProjectReference` the other way).
- Tests under `apps/api/tests/`: `CustomerService.UnitTests` (xUnit + Moq + coverlet), `CustomerService.IntegrationTests` (xUnit + `Microsoft.AspNetCore.Mvc.Testing` + Testcontainers).

## Local tools

`dotnet-tools.json` at the repo root pins:
- `dotnet-ef` 10.0.14 — run `dotnet tool restore` once per clone, then `dotnet ef ...` (see the `entity-framework` skill).
- `dotnet-stryker` 5.0.0 — mutation testing, config at `apps/api/tests/CustomerService.UnitTests/stryker-config.json` (thresholds: high 80, low 60, break 0). Run from that directory: `dotnet stryker`.

## Build / test

```
dotnet build apps/api/CustomerService.slnx
dotnet test apps/api/tests/CustomerService.UnitTests
dotnet test apps/api/tests/CustomerService.IntegrationTests
```

Coverage gate (`CustomerService.UnitTests.csproj`): `dotnet test apps/api/tests/CustomerService.UnitTests /p:CollectCoverage=true` must stay at or above 80% line coverage (excludes `Program.cs`, `CustomerPersistence.cs`, and `Data/Migrations/*.cs`).

Integration tests default to a real SQL Server 2022 container via Testcontainers (needs Docker). Without Docker, run them against SQLite instead: `INTEGRATION_TEST_DB=sqlite dotnet test apps/api/tests/CustomerService.IntegrationTests`.

## Conventions

- Primary constructors for services (`public class CustomerService(ICustomerRepository repository, ...)`), records for DTOs/contracts.
- DI registration happens directly in `apps/api/src/CustomerService.Api/Program.cs`, or via an extension method for a whole subsystem (e.g. `AddCustomerPersistence` in `CustomerPersistence.cs`). There's no separate startup/module class per feature.
- Domain/application exceptions (`NotFoundException`, `ConflictException`, `UnauthorizedException`, `FieldValidationException`, `CustomerStateException`, `CustomerValidationException`) are mapped to HTTP status in one place: `apps/api/src/CustomerService.Api/Errors/GlobalExceptionHandler.cs`. Add new exception types there, not in a controller `catch`.

## Adding a C# project reference

Respect the one-directional layering. Check `ProjectReference`s with:
```
grep -A2 ProjectReference apps/api/src/*/*.csproj
```
`CustomerService.Domain` has zero `PackageReference`/`ProjectReference` entries — keep it that way; framework/EF Core packages belong in `Infrastructure` or `Api`.
