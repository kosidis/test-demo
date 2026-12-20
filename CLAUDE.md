# test-demo

## What this is

A customer-record management product shipped as three independently deployed apps that share one backend API:

- `apps/api` — .NET 10 ASP.NET Core API (`CustomerService.*`). Owns customers, users and auth sessions, backed by SQL Server.
- `apps/web` — Next.js 16 / React 19 admin UI for listing, searching, creating, editing and deleting customers. All API calls happen server-side (server actions and route handlers); the browser never talks to the API directly.
- `apps/android` — Kotlin/Compose mobile client for the same API, with its own session storage and TLS trust setup for local dev.
- `infra/` is **not** part of the product. It stands up a local kind cluster running LiteLLM for shared team model access and is unrelated to `apps/*`.

There is no committed CI pipeline (no `.github/workflows`) and no root docker-compose file. `.claude/pre-pr-checks` is this repo's local stand-in for CI — see **CI/CD** below.

## Local setup

### API (`apps/api`)

1. Prerequisites: .NET 10 SDK, a SQL Server instance reachable at the connection string in `apps/api/src/CustomerService.Api/appsettings.Development.json` / `appsettings.json`. No compose file exists; start SQL Server yourself, for example:
   ```
   docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=Your_strong_Passw0rd" -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
   ```
   (the password above must match `ConnectionStrings:CustomerDb` in `appsettings.json`, or override it with `ConnectionStrings__CustomerDb`).
2. Restore the local dotnet tools: `dotnet tool restore` (installs `dotnet-ef` and `dotnet-stryker` pinned in `dotnet-tools.json`).
3. Apply migrations: `dotnet ef database update --project apps/api/src/CustomerService.Infrastructure --startup-project apps/api/src/CustomerService.Api`. Or set `Database:ApplyMigrationsOnStartup=true` to let `Program.cs` migrate and seed the default admin on boot.
4. Run: `dotnet run --project apps/api/src/CustomerService.Api` (http://localhost:5062, https://localhost:7070 per `launchSettings.json`).
5. Env vars read by the API: `ConnectionStrings:CustomerDb`, `Database:ApplyMigrationsOnStartup`, `Seed:DefaultAdminPassword`.

### Web (`apps/web`)

1. Prerequisites: Node 24 (the Dockerfile base), npm.
2. `cd apps/web && npm ci`.
3. Run: `API_BASE_URL=http://localhost:8080 npm run dev` (http://localhost:3000) — point `API_BASE_URL` at wherever the API from above is listening.
4. Other env vars: `SESSION_COOKIE_SECURE` (`"true"` in real environments; the dev values default it off).

### Android (`apps/android`)

1. Run `apps/android/scripts/dev-tls.sh` once to generate a local dev CA/server cert pair under `dev-certs/` (gitignored) and copy the public CA into `app/src/debug/res/raw/dev_ca.pem` so the debug build trusts your local API over TLS. Packaging the debug variant fails with a clear Gradle error if this hasn't been run.
2. Build/test via Gradle (`./gradlew test`, `./gradlew assembleDebug`); the emulator reaches the API at `10.0.2.2`.

### Known gap — committed private key

`dev-cert/` (singular, tracked in git) contains a real CA and server **private key** (`ca.key`, `server.key`). The `.gitignore` only excludes `dev-certs/` (plural, the directory the dev-tls script actually writes to), so this pair was committed by mistake. Treat it as compromised: regenerate it, stop tracking `dev-cert/`, and don't reuse these keys for anything that matters. Do not add new content under `dev-cert/`.

## Build / test / run

| App | Build | Test | Run |
|---|---|---|---|
| `apps/api` | `dotnet build apps/api/CustomerService.slnx` | `dotnet test apps/api/CustomerService.UnitTests` / `...IntegrationTests` | `dotnet run --project apps/api/src/CustomerService.Api` |
| `apps/web` | `npm run build` (in `apps/web`) | `npm test` / `npm run test:coverage` | `npm run dev` / `npm start` |
| `apps/android` | `./gradlew assembleDebug` (in `apps/android`) | `./gradlew test` | run from Android Studio or `./gradlew installDebug` |

Integration tests (`CustomerService.IntegrationTests`) default to spinning up real SQL Server 2022 via Testcontainers/Docker. Set `INTEGRATION_TEST_DB=sqlite` to run them against SQLite in-memory instead, when Docker isn't available.

Mutation testing: `dotnet stryker` from `apps/api/tests/CustomerService.UnitTests` (config in `stryker-config.json`, threshold 80% high / 60% low / break at 0%). Line-coverage gate: `dotnet test /p:CollectCoverage=true` must stay at or above 80% (see the `UnitTests.csproj` `<Threshold>`). The web app's `npm run test:coverage` enforces its own 80% global gate (excluding only `layout.tsx` and `customers/loading.tsx`).

## Conventions

- **Clean/Onion architecture in `apps/api`, strictly one-directional:**
  `CustomerService.Domain` (zero dependencies: entities, value objects, repository interfaces like `ICustomerRepository`) ←
  `CustomerService.Application` (use-case services such as `CustomerService.cs`/`AuthService.cs`, depends only on Domain) ←
  `CustomerService.Infrastructure` (EF Core `DbContext`, migrations, repository implementations, depends on Application+Domain) ←
  `CustomerService.Api` (controllers, auth handler, `Program.cs` composition root, depends on everything).
  Never add a `ProjectReference` that points the other way (e.g. Domain must never reference Application).
- **Domain entities are self-validating aggregates.** `Customer` (`apps/api/src/CustomerService.Domain/Customer.cs`) has a private constructor, mutates only through named methods (`Register`, `ChangeContactDetails`, `SubmitForReview`, `Approve`/`Reject`), and throws `CustomerStateException`/`CustomerValidationException` for invalid transitions or input. Follow this pattern for new domain behaviour — don't add public setters.
- **Optimistic concurrency via a `Revision` counter**, not EF's rowversion: `Customer.Revision` is marked `IsConcurrencyToken()` in `CustomerDbContext`, and `CustomerRepository.SaveAsync` catches `DbUpdateConcurrencyException` and `DbUpdateException` (unique-index violation 2601/2627) and rethrows them as `CustomerConcurrencyException`/`ConflictException.DuplicateEmail`.
- **Error mapping is centralized.** Application/domain exceptions (`NotFoundException`, `ConflictException`, `UnauthorizedException`, `FieldValidationException`, `CustomerStateException`, `CustomerValidationException`) are translated to HTTP status + `ProblemDetails` in one place: `apps/api/src/CustomerService.Api/Errors/GlobalExceptionHandler.cs`. Add a new domain/application exception there rather than catching it in a controller.
- **DI composition root is `Program.cs` only.** Services are registered with `AddScoped`/`AddSingleton` directly in `Program.cs` (or an extension method like `AddCustomerPersistence` for a whole subsystem); there's no separate module/startup-class convention to match.
- **Primary constructors + records are the norm** for services and DTOs (e.g. `public class CustomerService(ICustomerRepository repository, ...)`, `public record CreateCustomerRequest(...)`). `Nullable` and `ImplicitUsings` are enabled project-wide.
- **Web: server-only API access.** Every `apps/web/src/lib/api/*` call goes through `apiFetch` (`src/lib/api/http.ts`), which reads the bearer token via `getSessionToken()` (`src/lib/auth/session.ts`) and throws a typed `ApiError` (status, title, detail, per-field errors) on non-2xx. Mutations are Next.js server actions (`"use server"`, e.g. `src/app/customers/actions.ts`) that call the API, map `ApiError` to a `CustomerFormState`, and `redirect()`/`revalidatePath()` — never call `apiFetch` from a client component.
- **Web: `apps/web/AGENTS.md` warns Next.js 16 has breaking changes vs. older training data** — check `node_modules/next/dist/docs/` before writing Next.js code that uses APIs you're not certain are current.

## Database changes

EF Core Code First. The `dotnet-ef` CLI tool is pinned in `dotnet-tools.json` (run `dotnet tool restore` once).

- **Add a migration:** edit the `CustomerDbContext.OnModelCreating` mapping (or the entity) in `CustomerService.Domain`/`CustomerService.Infrastructure`, then:
  ```
  dotnet ef migrations add <Name> --project apps/api/src/CustomerService.Infrastructure --startup-project apps/api/src/CustomerService.Api
  ```
- **Apply migrations:** `dotnet ef database update --project apps/api/src/CustomerService.Infrastructure --startup-project apps/api/src/CustomerService.Api`, or boot the API with `Database:ApplyMigrationsOnStartup=true` (see `CustomerPersistence.MigrateDatabaseAsync`, which retries on SQL error 1801 — "database already being created" — for safe multi-replica startup).
- **Roll back:** `dotnet ef database update <PreviousMigrationName> --project ... --startup-project ...`, then delete the newer migration files with `dotnet ef migrations remove`.
- Migrations live in `apps/api/src/CustomerService.Infrastructure/Data/Migrations/`; both coverage and mutation-testing configs exclude that folder (`**/Data/Migrations/*.cs`) — don't hand-edit a committed migration once applied anywhere.

## How to add new code

### Add or edit an API endpoint (`apps/api`)

1. **Domain** — add/extend the entity or value object in `CustomerService.Domain` (e.g. a new `Customer` method, or a new exception type in `CustomerExceptions.cs`). Keep mutation behind named methods, not public setters.
2. **Application** — add the use case to the relevant service interface + implementation in `CustomerService.Application/Services` or `/Identity` (e.g. `ICustomerService`/`CustomerService.cs`), translating domain exceptions where needed.
3. **Infrastructure** — if the change touches persistence, update `CustomerRepository`/`CustomerDbContext` and add an EF migration (see **Database changes**).
4. **Api** — add the controller action in `Controllers/*Controller.cs`, wire request/response contracts in `Contracts/*.cs`, apply `[Authorize(Policy = AuthPolicies.AdminOnly)]` (or `SignedIn`) as appropriate, and list every `ProducesResponseType` the action can return.
5. **Tests** — add a unit test under `CustomerService.UnitTests/Services` or `/Controllers` and an integration test under `CustomerService.IntegrationTests` (using `CustomerApiFactory.CreateSignedInClientAsync` for authenticated calls).
6. **Verify:** `dotnet test apps/api/tests/CustomerService.UnitTests` and `...IntegrationTests` (or `INTEGRATION_TEST_DB=sqlite dotnet test ...IntegrationTests` without Docker).

Editing an existing endpoint: follow the same four layers top-down, but also check every controller action and test that references the changed service method or contract — `CustomerContracts.cs`/`AuthContracts.cs` are shared DTOs read by both the API and its tests.

### Add or edit a web page/action (`apps/web`)

1. Add the route under `src/app/<route>/page.tsx` (App Router); add a `"use server"` action file alongside it (e.g. `src/app/customers/actions.ts`) for mutations.
2. Add/extend the typed API call in `src/lib/api/*.ts` (e.g. `customers.ts`), returning/throwing through `apiFetch`/`ApiError`.
3. Map `ApiError` statuses to form state in the action (see `toFormState` in `src/app/customers/actions.ts` for the pattern: 400 → field errors, 409 → conflict message, 401 → redirect to `/login`).
4. Add a component under `src/components/` if the page needs new UI, and a test under `src/__tests__/`.
5. **Verify:** `cd apps/web && npm run lint && npm run typecheck && npm test`.

## CI/CD

No CI pipeline is committed to this repo yet (no `.github/workflows`). Until one exists, `.claude/pre-pr-checks` is the enforced local gate — it runs before every `gh pr create`/`gh pr edit` (via the shift-workflow `pre-pr-checks` hook) and blocks the PR on a non-zero exit:

- `dotnet build apps/api/CustomerService.slnx`
- `dotnet test apps/api/tests/CustomerService.UnitTests`
- `dotnet test apps/api/tests/CustomerService.IntegrationTests` (skipped with a warning if Docker isn't available)
- `cd apps/web && npm run lint && npm run typecheck && npm test`

Run the same commands yourself before pushing to catch failures early.

## Superpowers (mandatory)

Every agent working in this repo MUST use the installed `superpowers` skills for the workflows below — **`using-superpowers`** is the entry skill that routes to the right one. These are binding directives, not suggestions:

- **Plan before building.** `brainstorming` to explore/refine an approach, `writing-plans` to author the implementation plan, `executing-plans` to carry an approved plan out — required before multi-step or architecture-touching work (e.g. anything that adds a migration or touches more than one of the Domain/Application/Infrastructure/Api layers).
- **Design visually.** When a plan or design describes a flow or API interaction, use shift-workflow's bundled `design-diagrams` skill — mermaid in the markdown, never in a Jira description.
- **Build with discipline.** `test-driven-development` (tests first), `systematic-debugging` (structured root-causing), `verification-before-completion` (prove the change works — run the relevant `dotnet test`/`npm test` command above before declaring done).
- **Isolate & parallelize.** Always work in a git worktree, even solo, via `using-git-worktrees`. Worktrees live under the gitignored `.claude/worktrees/`. Decompose and dispatch development work across parallel subagents per `parallel-development`.
- **Review.** `requesting-code-review` before merging, `receiving-code-review` to act on feedback.
- **Wrap up.** `finishing-a-development-branch` to land a branch cleanly.
- **Author skills.** `writing-skills` (with `skill-creator`) when adding a new repo skill.
- **Compound — leave the next session smarter.** Invoke `distilling-lessons` at the end of a branch, or after a hard-won fix, to push durable rules back into a repo skill or `docs/lessons/LESSONS.md`. Route delegated work by tier with `model-routing` — default down, escalate only when the task earns it.

**Hook-enforced local rules** (shift-workflow plugin). Every rule below is enforced by a hook and cannot be bypassed, except the last two (**attribution settings**, **model defaults**), which are `.claude/settings.json` defaults, not hooks. Each guard degrades to a no-op and blocks only on a positive match:

- **Plan before implement** — a repo-code edit is blocked until the session shows a plan signal (plan-mode approval or a superpowers planning skill).
- **Require plan approval** — a plan written under `docs/superpowers/` needs a genuine human turn after it before implementation can proceed; the agent cannot self-approve.
- **Flat branch names** — branches must be flat (no `/`) and ticket-prefixed: `no-ticket-<slug>` or `<TICKET-ID>-<slug>`.
- **Worktree path** — `git worktree add` targets must be under `.claude/worktrees/`.
- **Work in a worktree** — repo-code edits must happen in a linked worktree, never the primary working tree, with no solo/serial exception.
- **Prefer subagents / named agents** — dormant here (no `.claude/agents/` yet); activates automatically if one is added.
- **No writes to main/master** — commit and push to a branch, then open a PR.
- **Pre-PR checks** — `gh pr create`/`gh pr edit` is blocked until `.claude/pre-pr-checks` exits 0.
- **Require pr-author for PR authoring** — PR creation, or any `gh pr edit` that changes body/title, must go through the `pr-author` agent.
- **Tokensave first** — code exploration must use the tokensave MCP tools, not read/grep sweeps; the graph re-syncs automatically after every edit.
- **Signed commits** — every commit must be signed (SSH signing or a cached-passphrase GPG agent; no interactive prompts).
- **No AI attribution in commits** — no `Co-Authored-By: Claude`/`noreply@anthropic.com` trailers.
- **Attribution settings** — `.claude/settings.json`'s `attribution` block suppresses the harness's own auto-appended byline; complementary to, not a replacement for, the no-AI-attribution hook.
- **Model defaults** — `.claude/settings.json` pins `model`/`effortLevel`/`advisorModel` so every session starts from the same cost-sane tier.

_Generated by shift-core plugin version 0.3.6._
