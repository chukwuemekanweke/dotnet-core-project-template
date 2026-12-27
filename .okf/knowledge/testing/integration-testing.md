---
type: testing
title: Integration Testing Conventions
description: Lifecycle, scope, naming and cleanup rules for integration tests across WebAPI, Consumer and Jobs, including Testcontainers usage
resource: okf://knowledge/testing/integration-testing
tags:
    - constraint
    - testing
    - integration-tests
governance: constraint
code_refs:
    - tests/integration/**
    - scripts/test-local.ps1
sources:
    - kind: file
      path: AGENTS.md
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Projects and scope

Separate integration test projects for `WebAPI`, `Consumer`, `Jobs`, `DatabaseMigrator` (plus `Observability` for
collector/tracing infra checks). `DatabaseMigrator` integration tests are the exception to happy-path-only: its exit
code is the deployment contract, so they also cover failure exit codes by launching the built executable as a
child process (see [[database-migrations]]). Other integration tests cover the **happy path only** — one test per
endpoint/handler/background-service covering the most meaningful end-to-end path. Additional scenarios beyond the happy path are secondary, not the primary expectation.

## Layout

- Mirror the production feature-folder structure (see [[vertical-slices]]); one endpoint scenario per file.
- Multi-action controllers get endpoint-specific subfolders under the controller's feature folder; single-action controllers keep the test directly in the feature folder.
- Every WebAPI action, every Consumer handler, and every Jobs background service gets an integration test when added.

## Lifecycle

- Every integration test class implements `IAsyncLifetime`.
- `InitializeAsync`: seed data, create prerequisite records, create any SQL view/function/procedure the scenario needs.
- `DisposeAsync`: delete records created/touched by the test, clear test doubles/in-memory stores. Cleanup is explicit and targeted — never a vague global wipe when only a few records were touched.
- Use `Given / When / Then` structure only inside the test method (typically local anonymous functions); helper methods outside that structure use normal verb-based names.
- Naming follows the same `When_{ActionUnderTest}_With{ParametersOfTest}_Should` convention as unit tests where practical.

## Current conventions

- Testcontainers back integration dependencies; shared container setup lives in the project fixture, per-test data setup/cleanup lives in the test class.
- Integration tests fail closed: when Docker is unavailable a fixture throws, so the run fails. Never convert a missing Docker daemon (or any unavailable dependency) into a skipped test.
- WebAPI auth integration tests delete the authentication records for the email used by the scenario.
- Passkey workflow tests replace the framework `IPasskeyHandler<AppUser>` boundary while retaining
  real PostgreSQL and Redis containers. They verify credential and session persistence plus
  one-time challenge consumption/replay; native WebAuthn cryptography remains covered by the
  framework and eventual browser interoperability checks with an established authenticator, never
  by a custom test authenticator.
- Historical subscription analytics scenarios (`Subscriptions/AdminSubscriptions/Analytics`) replay real domain
  lifecycle methods at past instants, then backdate only `SubscriptionPeriod.CreatedAtUtc` with
  `ExecuteUpdateAsync`, because the audit interceptor stamps it with the current time while analytics treats
  it as the persistence instant. Never seed analytics state by writing mutable subscription columns directly.
- Role mappings always combine several permissions, so a test that must prove one permission works on its
  own (for example `tenants.read` without `subscriptions.allocate`) replaces `IUserPermissionService` with
  `Infrastructure/GrantedPermissionService` through the factory `configureServices` hook (exposed by
  `AdminSubscriptionIntegrationTestBase`). Active-session checks stay real; keep role-based tests alongside.
  The double reports no roles from `GetEffectiveAuthorizationAsync`, so never use it to test
  `/authentication/me/permissions`. Use real role grants for that endpoint. Its dependency-failure test
  swaps in a throwing `IUserPermissionService` the same way.
- Financial-document tests derive from `FinancialDocuments/FinancialDocumentIntegrationTestBase`, which seeds real
  tenants, stakeholders, billing accounts, purchases and payments. Its cleanup runs in one transaction with
  `SET LOCAL session_replication_role = replica` (the Testcontainers user is a superuser), because the integrity
  triggers reject deleting issued documents. Use that privileged path only for test cleanup, never in tests of the
  guarantees themselves. Seeded users are email-verified (`EmailOf`, `SeededPassword`, plus an `AdminStakeholderId`
  with no billing account), so `FinancialDocuments/Reading/FinancialDocumentReadIntegrationTestBase` signs real
  customers and role-granted admins in over HTTP. Read-model joins need `UseSeededProviderAsync` because seeded
  payments use random provider ids.
- Concurrency, uniqueness and immutability claims need real PostgreSQL evidence, not substitutes. Use parallel
  handler calls in separate scopes, or hold one transaction open uncommitted while a competing handler blocks, then
  commit it. Also attempt `ExecuteUpdate`, `ExecuteDelete`, raw SQL and detached-entity writes.
- Consumer and Jobs integration tests cover real handlers and background services in addition to health
  endpoints. They create application, outbox, messaging, and payment/subscription state, so each scenario
  must retain targeted cleanup for every record or temporary resource it owns. Worker hosts are stopped
  before final database cleanup so background processing cannot recreate state during teardown.

## Optional local container reuse

`scripts/test-local.ps1 -Mode Integration -ReuseContainers` enables experimental Testcontainers reuse only
for WebAPI, Consumer, and Jobs. Direct `dotnet test`, CI, DatabaseMigrator, and Observability always use fresh
containers. Reuse requires the script-provided checkout scope and active session token; the script holds an
exclusive lock, marks the session active/clean/dirty, and rejects reuse after a failed or interrupted run
until `.\scripts\test-local.ps1 -Mode Reset` succeeds.

Reusable resources carry exact checkout, project, dependency, and configuration-version labels. This keeps
separate checkouts and generated applications isolated while retaining Testcontainers' own configuration hash.
Dynamic host ports remain enabled and connection details are resolved after every start. Reuse-enabled database
names are stable and project-specific (`backend_template_{webapi|consumer|jobs}_tests`); fresh mode keeps its
GUID-suffixed database names. Before every reuse-enabled execution, the fixture drops and recreates its stable
PostgreSQL database and flushes Redis. Consumer and Jobs additionally wait for the Rabbit application to report
running, then delete and recreate the `/` virtual host and restore the test-user permissions. Existing migrations,
seeds, and targeted per-test cleanup still run on every test execution.
The Jobs outbox scenario explicitly removes its GUID-named subscriber queue, dead-letter queue, and dead-letter
exchange after stopping the subscriber; do not replace that with a broker-wide purge.

Disposing a reusable Testcontainers 4.14 container stops it but retains it for the next compatible run; it is
not left consuming runtime resources. Reset selects containers by exact ownership labels, verifies those labels,
and removes only the current checkout's containers and their container-owned anonymous volumes. Switching to a
branch with incompatible container configuration can require an explicit reset; the per-run state reset protects
test isolation but does not replace the script's dirty-session guard or ownership-label checks.
