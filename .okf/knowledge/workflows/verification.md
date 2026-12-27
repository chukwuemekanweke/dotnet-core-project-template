---
type: workflow
title: Repository Verification Order
description: Format, then build, then test — always sequential, never parallel dotnet build/test
resource: okf://knowledge/workflows/verification
tags:
    - constraint
    - workflow
    - verification
    - build
    - test
governance: constraint
code_refs:
    - BackendProjectTemplate.slnx
    - scripts/test-local.ps1
    - scripts/git-workflow.ps1
    - .github/workflows/ci.yml
sources:
    - kind: file
      path: AGENTS.md
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Standard local verification

Run `.\scripts\test-local.ps1 -Mode Verify` before considering implementation complete. It is the
single implementation used by local Git automation and performs these phases sequentially:

1. `dotnet format <solution> style --no-restore --verify-no-changes --diagnostics IDE0005`
2. `dotnet build <solution> --no-restore -m:2`
3. Each solution test project, one at a time, with `dotnet test <project> --no-restore --no-build`

The explicit project loop is the reliable serialization boundary; it does not depend on solution-level
MSBuild scheduling to prevent integration projects from overlapping. Every execution mode acquires one
checkout-scoped operating-system file lock before formatting, building, or testing and holds it through the
complete run. A second script invocation fails fast, while an unlocked lock file is harmless. This coordinates
only `test-local.ps1` invocations; direct `dotnet build` or `dotnet test` commands are outside that boundary.
Build worker count is configurable, with two as the local default.

## During implementation

Use the smallest relevant scope: `-Mode Unit`, `-Mode Integration`, or `-Mode Project -Project <name>`,
plus `-Filter` where useful. A domain change normally starts with Domain unit tests; an endpoint or worker
change starts with its unit and corresponding integration project. Shared infrastructure can require several
projects. Targeted runs reduce iteration cost but never replace the final full verification.

`-Mode All` runs all discovered projects sequentially without the explicit format/solution-build phases.
Unit, Integration, All, and Project apply `-BuildWorkers` to each build-bearing `dotnet test`; `-NoBuild` is an
explicit optimization only when current binaries already exist. `-DryRun` performs read-only discovery and
validation, prints the planned commands, and creates no lock or test state.

Common commands are:

- Full verification: `.\scripts\test-local.ps1 -Mode Verify`
- Unit only: `.\scripts\test-local.ps1 -Mode Unit`
- Integration only: `.\scripts\test-local.ps1 -Mode Integration`
- One project: `.\scripts\test-local.ps1 -Mode Project -Project WebAPI.IntegrationTests`
- One scenario: `.\scripts\test-local.ps1 -Mode Project -Project WebAPI.IntegrationTests -Filter "FullyQualifiedName~When_GrantingEntitlements"`
- Lower build concurrency: `.\scripts\test-local.ps1 -Mode Verify -BuildWorkers 1`
- Preview: `.\scripts\test-local.ps1 -Mode Verify -DryRun`

Normal local runs do not collect coverage. CI remains owned by the shared `devops-toolkit` workflow and retains
its full discovery, coverage, artifact, and quality-gate behavior.
