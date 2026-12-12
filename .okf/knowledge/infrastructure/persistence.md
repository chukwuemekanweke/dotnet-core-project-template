---
type: infrastructure
title: Persistence Conventions (EF Core, Repositories, Specifications)
description: How data access is structured — AppDbContext/AppReadDbContext split, repository and specification pattern, interceptors for audit/soft-delete and observability
resource: okf://knowledge/infrastructure/persistence
tags:
    - constraint
    - infrastructure
    - persistence
    - ef-core
    - postgres
governance: constraint
code_refs:
    - src/BackendProjectTemplate.Infrastructure/Persistence/**
    - src/BackendProjectTemplate.Domain/Common/Persistence/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Infrastructure/Persistence/EfRepository.cs
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Shape

- PostgreSQL via EF Core. `AppDbContext` (writes) and `AppReadDbContext` (read models) both derive from `AppDbContextBase`; entity configurations live under `Persistence/Configurations/` (one `IEntityTypeConfiguration<T>` per entity).
- Domain code depends on repository/specification abstractions defined in `Domain` (e.g. `IAggregateRoot`-based repositories, `SpecificationEvaluator`); `Infrastructure` provides
  `EfRepository`/`EfReadRepository` implementations. Do not query `DbContext` directly from Application — go through a repository or read-model repository.
- List endpoints use keyset (cursor) pagination, never offset paging: request `cursor` + `limit`
  (`CursorPagination.DefaultLimit` 20, `MaxLimit` 100), response `items` + `nextCursor` (`null` on the last page), no
  total count. Repositories order by a key plus a unique `Id` tie-breaker in the same direction, filter strictly past
  the cursor position, `Take(limit + 1)` to detect `HasMore`, and handlers encode the last returned item.
  `CursorPagination` encodes `(DateTimeOffset, Guid)` positions; financial documents use the sort-aware
  `FinancialDocumentCursor`, which rejects a cursor replayed with another sort. Validators reject undecodable cursors
  with 400. `Specification` has `ApplyLimit` only (no `Skip`). Back each keyset order with a matching
  `(key, Id)` index. External provider paging contracts (e.g. SafeHaven) are separate and unchanged.
- Cross-cutting persistence behavior (audit fields, soft delete, observability spans around commands) is implemented via `SaveChangesInterceptor`s (`AuditAndSoftDeleteInterceptor`,
  `ObservabilityCommandInterceptor`), not by repeating that logic in each handler.
- Database-enforced domain invariants surface to Application/Consumer code as domain exceptions through a
  write-context `SaveChangesInterceptor` (e.g. `SubscriptionConflictTranslationInterceptor` for named
  exclusion/unique constraints and aggregate row-version conflicts), so Application never references EF
  Core or Npgsql. Constraints EF cannot model (exclusion constraints) are added with `migrationBuilder.Sql`
  in the migration; required extensions are declared with `HasPostgresExtension` so the snapshot tracks them.
- EF Core reports row-version conflicts (`DbUpdateConcurrencyException`) through the interceptor's
  `ThrowingConcurrencyException(Async)` hook, not `SaveChangesFailed`, and wraps anything thrown there in a
  `DbUpdateException`. `FinancialDocumentConflictTranslationInterceptor` shows the working pattern: translate in the
  hook, then unwrap in `SaveChangesFailed`. A translator that only overrides `SaveChangesFailed` lets raw
  concurrency exceptions escape.
- Child entities with client-generated `Guid.CreateVersion7()` keys that are added through a tracked parent's
  collection need `ValueGeneratedNever()` on the key. Otherwise EF treats the new child as an existing row and issues
  an UPDATE that affects 0 rows. Map read-only collections as navigations with `HasField("_backingField")` so
  specifications can `AddInclude(x => x.Collection)`. `SubscriptionRenewalAttemptConfiguration` and
  `InvoiceLineConfiguration` follow this; check any new child collection for it.
- `AuditAndSoftDeleteInterceptor` turns a Deleted `ISoftDelete` entity into a Modified one, and resets its owned
  values (e.g. an invoice line's `TaxSnapshot`) from Deleted to Unchanged. Otherwise the soft-delete UPDATE nulls the
  owned columns that share the owner's row.
- Records that must stay immutable even outside EF (`ExecuteUpdate`, `ExecuteDelete`, raw SQL) use PostgreSQL
  BEFORE triggers created with `migrationBuilder.Sql` and dropped first in `Down`. They raise
  `integrity_constraint_violation` with a constraint-name prefix the conflict translator recognizes (see
  [[financial-documents]]).
- `CurrentActorAccessor` resolves the acting stakeholder for audit fields; use it instead of re-deriving the actor from `HttpContext` in Infrastructure/Application code.
- Read-only, denormalized query paths (e.g. `StakeholderReadModelRepository`, `WalletTransactionReadModelRepository`) go through `AppReadDbContext`, not the write context.

## Constraint

New entities need an explicit `IEntityTypeConfiguration<T>` — do not rely on EF Core conventions alone for anything with non-trivial constraints, indexes, or owned types. New aggregates need a
specification-based query path rather than ad hoc LINQ scattered across handlers.
