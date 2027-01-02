---
type: infrastructure
title: Observability Implementation Conventions (OTel, Tail Sampling, Actor Identity)
description: Custom telemetry context, StakeholderId actor convention, and the local-tail-sampling / cloud-adaptive-sampling split for traces
resource: okf://knowledge/infrastructure/observability
tags:
    - constraint
    - infrastructure
    - observability
    - otel
    - tracing
governance: constraint
code_refs:
    - src/BackendProjectTemplate.Infrastructure/Observability/**
    - src/BackendProjectTemplate.Domain/Common/Observability/**
    - src/BackendProjectTemplate.Jobs/Observability/**
    - src/BackendProjectTemplate.WebAPI/Infrastructure/GlobalExceptionHandler.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/RequestIdentifiers.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/CurrentActorMiddleware.cs
    - src/BackendProjectTemplate.Consumer/BaseMessageHandler.cs
    - src/BackendProjectTemplate.Infrastructure/Messaging/RabbitMqOutboxMessageDispatcher.cs
    - observability/otel-collector/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Infrastructure/Observability/CustomTelemetryContext.cs
generated:
    at: "2026-12-05T00:00:00Z"
    by: human
status: stable
---
## Actor identity in telemetry

Use `StakeholderId` in custom observability events/spans for actor or subject identification whenever it can be resolved (via `CustomTelemetryContext`); fall back to `UserId`/`Email`/other identifiers
only when `StakeholderId` is genuinely unavailable. See [[dotnet-style]].

## Sampling architecture — do not add head sampling to application code

- Application code always emits complete telemetry. There is no sampling decision in app code, and none should be added there.
- Local development relies on an OTel Collector `tail_sampling` processor (`observability/otel-collector/otel-collector.yml`) that keeps error-status traces, slow traces
  (`OTEL_TAIL_SAMPLING_LATENCY_MS`), and a probabilistic fraction of the rest (`OTEL_TAIL_SAMPLING_PERCENTAGE`). This only affects the local traces pipeline; logs/metrics and cloud OTLP export are
  untouched.
- Cloud (Grafana Cloud) relies on Grafana's own Adaptive Traces sampling, configured outside this repo — do not attempt to replicate or override that from application code.
- For tail sampling to have something to key off, code paths that own an `Activity` and encounter a failure must mark it `ActivityStatusCode.Error` and record the exception — see
  `GlobalExceptionHandler` (WebAPI), `RabbitMqOutboxMessageDispatcher`, and `BaseMessageHandler` (Consumer) for the existing pattern. Any new top-level error boundary (a new global exception handler, a
  new base message-handler type) should follow the same pattern.
- `GlobalExceptionHandler` marks only genuine server failures (500). `BadHttpRequestException` (its own 4xx
  status) is a client condition: logged at a lower level, `Activity` not errored. Client aborts (499) are
  handled by the framework before `IExceptionHandler` and are not errors.
- Request identifiers come from `WebAPI/Infrastructure/RequestIdentifiers.cs` and stay distinct: `traceId`
  = `Activity.TraceId` (32 hex, omitted without an active W3C trace; never `Activity.Id`), `correlation_id` =
  `HttpContext.TraceIdentifier` (ICurrentActor, audit rows, `OutboxMessage.CorrelationId`, RabbitMQ
  `correlation-id`), `flow.id` = validated `X-Flow-Id` (at most 128 chars of `[A-Za-z0-9._:-]`, single value) or a
  generated UUIDv7, cached per request and echoed in the `X-Flow-Id` response header.
  `CurrentActorMiddleware` tags the WebAPI request span with `correlation_id` and `flow.id` through
  `ICustomTelemetryContext`, matching the Consumer. `OutboxWriter` storing `Activity.Current?.Id` as the
  parent for the publish span is intentional (trace parenting, not the response `traceId`). See
  [[api-error-contract]].

## Constraint

Do not add probabilistic/head sampling logic in Application, WebAPI, Consumer, or Jobs code. If a new failure-handling boundary is added, mark its `Activity` as errored the same way the existing ones do, so local tail sampling keeps it.

## Payment events

- Keep payment observations at existing handler boundaries. Initiation and verified Bachs receipts follow
  their saves. Reconciliation events precede the batch save and consumer events can precede inbox persistence.
- The structured amount_major property is invariant decimal text in major units. Aggregate by currency_code.
  Do not treat event counts as durable ledger entries or use correlation identifiers as metric labels.

## Dashboard portability

Local JSON remains canonical.
The toolkit maps logical source UIDs, job and provider selectors, tags and links in memory from .github/grafana-dashboards.json and Environment settings.
Both deployments can emit identical service names.
Require isolated telemetry sources and verify OTLP log body parsing and metric labels before opt-in.
See [[ci-cd]].
