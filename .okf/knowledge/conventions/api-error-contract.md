---
type: convention
title: API Error Contract (Explicit ApiProblem Builder, Stable Codes)
description: Every WebAPI error is an RFC 9457 problem built explicitly through ApiProblem with a stable snake_case code, correlationId, flowId and W3C traceId; no response mutation; where codes live and which paths are excluded
resource: okf://knowledge/conventions/api-error-contract
tags:
    - constraint
    - conventions
    - webapi
    - problem-details
    - errors
governance: constraint
code_refs:
    - src/BackendProjectTemplate.WebAPI/Infrastructure/ApiErrors/**
    - src/BackendProjectTemplate.WebAPI/Infrastructure/RequestIdentifiers.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/AuthenticationErrorCodes.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/GlobalExceptionHandler.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/CurrentActorMiddleware.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/RateLimiting/ServiceCollectionExtensions.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/StepUpMfa/RequireStepUpMfaAttribute.cs
    - src/BackendProjectTemplate.WebAPI/Features/**/*ErrorCodes.cs
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/ApiErrors/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Infrastructure/ApiErrors/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Infrastructure/RequestIdentifiers/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.WebAPI/Infrastructure/ApiErrors/ApiProblem.cs
    - kind: file
      path: src/BackendProjectTemplate.WebAPI/Infrastructure/RequestIdentifiers.cs
    - kind: file
      path: src/BackendProjectTemplate.WebAPI/Infrastructure/ApiErrors/ApiErrorCodes.cs
generated:
    at: "2026-12-05T00:00:00Z"
    by: agent
status: stable
---
## Contract

Every WebAPI error body is `application/problem+json` with `status` (always equal to the HTTP status),
`title`, a stable lower snake_case `code`, `correlationId`, `flowId`, and `traceId` when a trace is active.
`type` comes from `ApiBehaviorOptions.ClientErrorMapping` (RFC 9110 links) and is otherwise absent; never
publish a project documentation URL as `type`. Validation problems are 400 `validation_failed` with `errors`.

- `traceId` = `Activity.Current.TraceId.ToHexString()` (32 hex) when `Activity.Current` is W3C; omitted
  otherwise. Never `Activity.Id`/`traceparent`, never a fallback value.
- `correlationId` = `HttpContext.TraceIdentifier` (`RequestIdentifiers.CorrelationId`), the value
  `CurrentActorMiddleware` stores on `ICurrentActor` and audit rows/outbox messages persist.
- `flowId` = `RequestIdentifiers.FlowId`: the `X-Flow-Id` header when it is one value of at most 128
  characters of `[A-Za-z0-9._:-]`, otherwise a generated UUIDv7 (`N` format); resolved once per request and
  cached in `HttpContext.Items`. Returned in the `X-Flow-Id` response header (set in `OnStarting`, so it
  survives the exception handler clearing headers).

## Construction (do not bypass)

- Build every error explicitly with `ApiProblem` (`Infrastructure/ApiErrors/ApiProblem.cs`). Controllers
  return `ApiProblem.BadRequest/Unauthorized/Forbidden/NotFound/Conflict/UnprocessableEntity/TooManyRequests/
  InternalServerError/ServiceUnavailable(HttpContext, code, detail, title)`, `ApiProblem.Validation(HttpContext,
  errors)` or `ApiProblem.Status(HttpContext, status, code, ..., extensions)`. Middleware/handlers use
  `ApiProblem.Create(...)` + `ApiProblem.WriteAsync(...)`. A code is mandatory; the builder throws for a
  status below 400 or a blank code.
- Never use `Problem()`, `ValidationProblem()`, `NotFound()`, `BadRequest("...")`, `Unauthorized()` or
  `ProblemDetailsFactory` for errors. MVC client-error mapping is off (`SuppressMapClientErrors`).
- Do not reintroduce response mutation: no `CustomizeProblemDetails`, result filters or enrichers that
  rewrite problems after construction, and do not write problems through `IProblemDetailsService` (its
  default writer adds its own `traceId`). `AddProblemDetails()` stays registered only because
  `UseExceptionHandler()` requires it.
- Framework boundaries call the builder directly: `InvalidModelStateResponseFactory`
  (`AddApiProblemDetails`), `ProblemDetailsAuthorizationResultHandler` (runs the default challenge/forbid
  first, keeps `WWW-Authenticate`), `RequireStepUpMfaAttribute`, the rate limiter `OnRejected` (keeps
  `Retry-After`), `CurrentActorMiddleware` (tenant check), `GlobalExceptionHandler`, and
  `UseApiStatusCodePages()` for empty error responses (404 unmatched route, 405 keeping `Allow`, 415).
- `GlobalExceptionHandler` writes 500 `internal_error`; `BadHttpRequestException` keeps its 4xx status with
  the generic code. Client aborts are handled by the framework (499) before `IExceptionHandler` runs.
- The tenant check runs only when the matched endpoint has `ControllerActionDescriptor` metadata, so routing
  404/405 are never masked as `tenant_header_required`.

## Codes

- Generic codes only in `ApiErrorCodes` (`ForStatus` is used only by status code pages and
  `BadHttpRequestException`). Feature codes live next to the feature: `SubscriptionErrorCodes`,
  `PaymentErrorCodes`, `ProviderErrorCodes`, `KycErrorCodes`, `StakeholderErrorCodes`, `CurrencyErrorCodes`,
  `AuditErrorCodes`, `AdminUserErrorCodes`, `FinancialDocumentErrorCodes`. Authentication/session codes stay in `AuthenticationErrorCodes`.
- Published codes are contract: never rename or repurpose one. Add a code only for an explicit domain/result
  status, never derived from message text, and add it to the catalog in
  `docs/architecture/api-error-contract.md`.
- `detail` is fixed safe text: no exception messages, stack traces, SQL, tokens or PII. Email confirmation
  collapses failures into `email_confirmation_failed` (anti-enumeration).

## Exclusions

Provider webhook receivers (Credo, Bachs, Mailtrap, KYCAID) keep plain-text 400/401 bodies and declare them
with `[ProducesResponseType<string>(..., "text/plain")]`; SafeHaven has no custom error body. Success
bodies, downloads, redirects, health/metrics/OpenAPI/Scalar, HEAD and client-aborted requests are not
problem responses. Webhook routes (`/api/v1/payments/webhooks`, `/api/v1/email-notifications/webhooks`,
`/api/v1/webhooks`) are excluded from the tenant check because providers never send `X-Tenant-Id`; a new
webhook route must be covered by that list.

## OpenAPI

`ApiProblemDetailsOpenApiDocumentTransformer` publishes `ApiProblemDetails` (required: status, title, code,
correlationId, flowId) and rewrites every 4xx/5xx response of non-webhook operations to
`application/problem+json` with it, plus a `default` response.

## Tests

Unit tests cover the builder (`Infrastructure/ApiErrors/`), identifiers (`Infrastructure/RequestIdentifiers/`),
the tenant middleware and controller results via `ProblemResultAssertions.ShouldBeProblem` /
`ShouldBeValidationProblem`; construct controllers with `.WithHttpContext()`. Integration tests in
`tests/integration/.../ApiErrors/` assert the serialized contract through real HTTP with
`ProblemResponseAssertions.ShouldBeProblemAsync` (32-hex `traceId`, `flowId` matching `X-Flow-Id`). The 500
path uses the test-only `ApiErrorsTestController`, added as an application part by that scenario only.
`When_CorrelatingRequest_AcrossAuditAndOutbox_Should` pins the request id with the test-only
`FixedRequestIdStartupFilter` and proves the problem `correlationId`, audit rows and outbox messages share it
(and the flow id).

See [[observability]] for identifier propagation and Activity error marking, and [[authentication]] and
[[authorization]] for the flows that emit authentication codes.
