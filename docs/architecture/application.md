# Solution structure and application design

Use the [dependency diagram](../../README.md#architecture) to decide which project owns a change. The [solution](../../BackendProjectTemplate.slnx) includes production and test projects.

| Project | Where a change belongs |
| --- | --- |
| Domain | Aggregate invariants, value types, specifications and interfaces for persistence and external services |
| Contracts | Cross-process commands, events and shared payment types |
| Application | Feature-specific commands, queries, handlers, validation and result models |
| Infrastructure | EF Core, Npgsql, Redis, HTTP clients, object storage and telemetry adapters |
| WebAPI | Routes, binding, endpoint authorization, middleware and HTTP response mapping |
| Consumer | Message handlers, inbox checks and asynchronous side effects |
| Jobs | Outbox dispatch, reconciliation and maintenance processors |
| DatabaseMigrator | One-shot database preparation, EF migrations, scripts and seeding |

## Follow a request

Start in [WebAPI payment features](../../src/BackendProjectTemplate.WebAPI/Features/Payments) and follow the request into [Application payment features](../../src/BackendProjectTemplate.Application/Payments/Features). The controller maps transport input and the handler coordinates domain operations. A payment specification expresses selection and tracking requirements. The repository translates it to a database query. Aggregates guard transitions and the unit of work saves changes.

Use AppDbContext for writes and AppReadDbContext for read models. Configure both PostgreSQL endpoints even when they point at the same development database. Keep tenant and owner checks in the use case and query. Read [authentication](authentication.md), [authorization](authorization.md) and [problem responses](api-error-contract.md) before adding a route. Use TimeProvider for clocks and UUIDv7 for message identifiers.

## Caching

[DistributedJsonCache](../../src/BackendProjectTemplate.Infrastructure/Caching/DistributedJsonCache.cs) serializes JSON through the Redis-backed distributed cache. Callers set expiration and can remove a key explicitly. GetAndRemoveAsync reads and then removes in separate operations. Do not assume atomic consumption.

[SubscriptionAnalyticsCache](../../src/BackendProjectTemplate.Application/Subscriptions/Analytics/SubscriptionAnalyticsCache.cs) keys results by endpoint and a digest of normalized filters. It checks again under a process-local keyed lock, computes the result on a miss and writes it for the supplied TTL. Read and write failures other than cancellation fall back to the underlying query or computed result. Other Redis users, including MFA proof storage, have their own failure behavior. Do not treat a cache outage as an authorization grant.

[Documentation index](../../README.md#documentation)
