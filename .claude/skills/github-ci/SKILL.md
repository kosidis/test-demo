---
name: github-ci
description: Use when asked how a change ships, what checks a PR must pass, or how to reproduce CI locally in this repo — there is no committed pipeline yet, so this skill covers the local pre-PR gate that stands in for it.
---

# How a change ships (no CI pipeline exists yet)

There is **no `.github/workflows` directory** in this repo — no committed CI pipeline, so nothing runs automatically on push or PR today. Until one is added, the enforced gate is local: `.claude/pre-pr-checks`, run by the shift-workflow plugin's `pre-pr-checks` hook before every `gh pr create`/`gh pr edit`, blocking the PR if it exits non-zero.

## Reproduce the gate locally

```
sh .claude/pre-pr-checks
```

It runs (see the script for the exact commands, kept in sync with this list):

1. `dotnet build apps/api/CustomerService.slnx`
2. `dotnet test apps/api/tests/CustomerService.UnitTests`
3. `dotnet test apps/api/tests/CustomerService.IntegrationTests` (skipped with a warning if Docker isn't available — it still runs in a real CI environment once one exists)
4. `cd apps/web && npm run lint && npm run typecheck && npm test`

## Merge / deploy flow

- No branch protection or required-check configuration is committed (would live under GitHub repo settings or a future `.github/workflows` file — neither exists yet).
- Each app ships its own Helm chart for deployment: `apps/api/helm/customer-service/` and `apps/web/helm/customer-service-web/`, each with `values-dev.yaml`/`values-staging.yaml`/`values-prod.yaml`. There's no committed automation that applies these charts — deployment is manual/external to this repo today.
- Container images: `apps/api/Dockerfile` and `apps/web/Dockerfile`, each multi-stage and already production-shaped (non-root user, minimal runtime base).

## If you're asked to add CI

There's no existing workflow to extend — any `.github/workflows/*.yml` added would be new. Base it on the same commands `.claude/pre-pr-checks` runs, split by app (`apps/api`, `apps/web`) with path filters, since the two stacks have no shared build step.
