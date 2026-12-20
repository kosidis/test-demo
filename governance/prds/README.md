# Governance docs

This directory is the governance root for `test-demo`, managed by the
`shift-sdlc-orchestrator` plugin's workflow skills (`/shift-sdlc-orchestrator:prd`,
`:tech-design`, `:decision`, `:tickets`, `:verify`). Its marker file is
`governance/.orchestrator.conf`, **not** the repo root — every orchestrator
command must be pointed at `governance/` explicitly, since the plugin's
default root-detection (`git rev-parse --show-toplevel`) resolves to the repo
root, not here.

## Layout

```
governance/
  .orchestrator.conf          marker + tracker config (this repo: github)
  prds/
    README.md                 this file
    <PRD-ID>/
      prd.md                  the PRD itself
      designs/
        <DESIGN-ID>.md        one tech design per design unit under this PRD
      test-plan.md             black-box test plan + requirement traceability matrix
      decisions/
        <ADR-ID>.md            architecture/product decision records (MADR-style)
```

Each `<PRD-ID>` directory is created on demand by `/shift-sdlc-orchestrator:prd`
when a new PRD starts — none are pre-created here.

## PRD index

| PRD-ID | Title | Status | Epics |
|---|---|---|---|

This table is kept refreshed by `/shift-sdlc-orchestrator:prd` on every PRD
lifecycle transition.
