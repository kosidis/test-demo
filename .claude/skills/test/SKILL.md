---
name: test
description: Use when asked to run tests in this repo, or after changing code in apps/api, apps/web, or apps/android, to pick the right test command and understand the coverage/mutation gates.
---

# Testing this repo

## apps/api

```
dotnet test apps/api/tests/CustomerService.UnitTests
dotnet test apps/api/tests/CustomerService.IntegrationTests
```

- Unit tests: xUnit + Moq, no external dependencies.
- Integration tests: xUnit + `Microsoft.AspNetCore.Mvc.Testing`, spin up the full API in-process (`CustomerApiFactory`) against a **real SQL Server 2022 container via Testcontainers** by default — requires Docker (or Podman; `WindowsPodman.cs` configures Testcontainers for Podman on Windows). Without Docker, run against SQLite instead:
  ```
  INTEGRATION_TEST_DB=sqlite dotnet test apps/api/tests/CustomerService.IntegrationTests
  ```
- Coverage gate: `dotnet test apps/api/tests/CustomerService.UnitTests /p:CollectCoverage=true` must stay ≥80% line coverage (excludes `Program.cs`, `CustomerPersistence.cs`, `Data/Migrations/*.cs`, and generated/compiler-generated code).
- Mutation testing (not part of the fast local loop — run on demand): `cd apps/api/tests/CustomerService.UnitTests && dotnet stryker` (thresholds: 80 high / 60 low / 0 break, config in `stryker-config.json`; `Program.cs`, `CustomerPersistence.cs`, and migrations are excluded from mutation too).

## apps/web

```
cd apps/web
npm test                 # Jest + React Testing Library, tests in src/__tests__
npm run test:coverage    # same, with the 80% global coverage gate
```

Coverage excludes only `src/app/layout.tsx` and `src/app/customers/loading.tsx`.

## apps/android

```
cd apps/android
./gradlew test                  # JVM unit tests: JUnit, MockK, Turbine, Robolectric
./gradlew connectedAndroidTest   # instrumented tests, needs a device/emulator
```

## After any change

Run the test suite for the app(s) you touched before considering the change done (see `verification-before-completion` in the Superpowers section of `CLAUDE.md`). A cross-app change (e.g. an API contract change) needs tests in both `apps/api` and whichever client (`apps/web`/`apps/android`) consumes it.
