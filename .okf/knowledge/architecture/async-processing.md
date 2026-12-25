---
type: architecture
title: Async Processing Architecture (Contracts, Outbox, Consumer, Jobs)
description: How commands/events cross process boundaries via the Contracts project, the transactional outbox, RabbitMQ, and the Consumer/Jobs hosts
resource: okf://knowledge/architecture/async-processing
tags:
    - constraint
    - architecture
    - messaging
    - async
governance: constraint
code_refs:
    - src/BackendProjectTemplate.Contracts/**
    - src/BackendProjectTemplate.Infrastructure/Messaging/**
    - src/BackendProjectTemplate.Jobs/OutboxProcessing/**
    - src/BackendProjectTemplate.Consumer/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Infrastructure/Messaging/OutboxWriter.cs
    - kind: file
      path: src/BackendProjectTemplate.Jobs/OutboxProcessing/OutboxMessageProcessor.cs
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Shape

- `Contracts` defines the commands and events that cross process boundaries (`BaseCommand`, `BaseEvent`, and concrete types like `UserCreated`, `UserActivityObserved`, `SuccessfulPaymentConfirmed`, `SendNotificationCommand`).
  Application, Infrastructure, Consumer and Jobs all reference `Contracts`; `Contracts` references nothing else in the solution.
- Application handlers that need to trigger async work write to the transactional outbox (`IOutboxWriter`) in the same database transaction as their domain change — never publish directly to RabbitMQ from a request-handling path.
- File exports follow the same rule: `ExportRequest` and `GenerateExportCommand` commit together; only Consumer
  generates and uploads the file. Jobs owns stale-lease recovery and expiration cleanup, not generation.
- `Jobs.OutboxProcessing.OutboxMessageProcessor` polls/listens (`OutboxNotificationListener`) for pending outbox rows and hands them to `RabbitMqOutboxMessageDispatcher`, which publishes to RabbitMQ and marks the row dispatched.
- Financial document resend uses `ICommandSender` and a deterministic message ID. PostgreSQL's existing outbox
  message-ID unique index resolves concurrent inserts. Only a collision on that index is treated as accepted,
  and the losing EF entry is detached. Duplicate acceptance is guaranteed while the outbox row is retained.
- `Consumer` hosts message handlers (subclassing `BaseMessageHandler`) that receive `Contracts` commands/events from RabbitMQ and perform the actual side effect (send email, credit wallet, activate subscription, etc).
  Inbound messages are deduplicated via a message inbox.

## Constraints

- Never publish to RabbitMQ directly from an Application/WebAPI request path; always go through the outbox so the write and the intent-to-publish commit atomically.
- New cross-process command/event types belong in `Contracts`, not defined ad hoc inside Application or Consumer.
- Every command and event `MessageId` must be a UUIDv7. `BaseCommand` and `BaseEvent` validate assignments,
  and the outbox, inbox and notification log validate the same invariant at their creation boundaries; do not
  bypass these guards or derive message IDs with another UUID version.
- Consumer handlers must be idempotent-safe against redelivery (see the message inbox pattern already used) and must mark their `Activity` as errored on failure — see [[observability]].
- Subscription renewal commands are additionally state-checked against their persisted collection deadline. Delayed
  initial/retry deliveries request expiry instead of starting a debit. Reconciliation may continue read-only provider
  verification after the boundary, but a missing provider reference is retained as an operationally visible ambiguous
  attempt rather than replaying a charge-capable operation after collection closed.
- A handler must never log a failure and return normally: `BaseMessageHandler` writes the inbox entry only on
  normal completion, and returning acknowledges the message. Broker semantics of
  `Chidelu.Integration.Messaging.RabbitMQ`: `CannotProcessMessageNonTransientException` (and deserialization
  failures) are nacked without requeue (dead-lettered at once) — use it for permanent data/config failures;
  `FailedToProcessMessageException` is also dropped without retry, so never use it for retryable work; any other
  exception is requeued until the quorum queue's delivery limit, then dead-lettered. Keep the broker exceptions in
  the Consumer: translate Application/Domain exceptions at the handler boundary.

- All RabbitMQ names are scoped by the hosting environment (`DOTNET_ENVIRONMENT`/`ASPNETCORE_ENVIRONMENT`,
  lower-cased) through `Infrastructure.Messaging.RabbitMqTopology`: exchanges are
  `{EventsExchange|CommandsExchange}.{environment}` and Consumer queues are
  `{ServiceName}.{environment}.events|commands`. Both the Jobs publisher and the Consumer subscriber must
  build names from `RabbitMqTopology.Create(options, hostEnvironmentName)`, never from raw options.
  Queue names are scoped to the virtual host rather than to an exchange, so without this segment hosts of
  the same application in different environments on a shared broker/vhost become competing consumers.
  Hosts that should not share queues must therefore run under different hosting environment names; the
  publisher declares exchanges without the mandatory flag, so publishing before the Consumer binds its
  queue drops the message. Environment names must be letters, digits and hyphens.

See [[persistence]] for how the outbox table itself is persisted, and [[unit-testing]]/[[integration-testing]] for handler/background-service test coverage requirements.
