---
type: architecture
title: Solution Boundaries and Dependency Rules
description: DDD project boundaries between Domain/Application/Infrastructure/WebAPI/Consumer/Jobs/Contracts and what may depend on what
resource: okf://knowledge/architecture/solution-boundaries
tags:
    - constraint
    - architecture
    - ddd
    - dependency-rules
governance: constraint
code_refs:
    - global.json
    - src/BackendProjectTemplate.Domain/**
    - src/BackendProjectTemplate.Application/**
    - src/BackendProjectTemplate.Infrastructure/**
    - src/BackendProjectTemplate.WebAPI/**
    - src/BackendProjectTemplate.Consumer/**
    - src/BackendProjectTemplate.Jobs/**
    - src/BackendProjectTemplate.Contracts/**
    - src/BackendProjectTemplate.DatabaseMigrator/**
sources:
    - kind: file
      path: AGENTS.md
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Solution boundaries

- The repository targets .NET 10 and `global.json` pins the installed 10.0 feature band so a newer machine-wide
  SDK cannot silently change compiler, restore or build behavior.

- `Domain` — entities, value objects, domain interfaces (including infrastructure-backed contracts such as caching/storage/persistence interfaces), domain services, specifications. No external dependency implementations here.
- `Application` — use cases organized by feature (vertical slices). Depends on `Domain` only.
- `Infrastructure` — implementations of `Domain` interfaces: EF Core persistence, Redis caching, Cloudflare R2 storage, RabbitMQ messaging, external API clients (Credo, SafeHaven), observability wiring.
- `WebAPI` — HTTP host and controllers only. No business logic, no direct infrastructure dependency implementations.
- `Consumer` — async message subscriber host (handles `Contracts` events/commands from RabbitMQ).
- `Jobs` — scheduled/background job host (outbox dispatch processing, reconciliation, health checks).
- `Contracts` — the shared wire-format project: commands and events exchanged between WebAPI/Application, the outbox, and Consumer/Jobs. Referenced by Application, Infrastructure, Consumer, Jobs — never the other way around.
- `DatabaseMigrator` — one-shot migration and pre/post-deploy SQL script execution only; exits `0`/nonzero and exposes no HTTP surface (see [[database-migrations]]).

## Dependency rules (hard constraints)

- Infrastructure concerns (EF Core, Redis, HTTP clients, Cloudflare R2, RabbitMQ) must live in `Infrastructure`, never in `Application` or `WebAPI`.
- Interfaces for infrastructure-backed behavior live in `Domain` (e.g. `IJsonCache`, `IObjectStorageService`), implementations live in `Infrastructure`.
- `Domain` abstractions should stay narrow and reflect only what `Application` currently needs — do not pre-build generic capability surfaces.
- `WebAPI` must not implement infrastructure directly; it calls into `Application`.

When adding a new capability, decide which project it belongs to using this table before writing code — do not default to the first project that "seems close enough."
