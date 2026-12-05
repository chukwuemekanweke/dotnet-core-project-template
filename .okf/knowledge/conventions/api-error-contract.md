---
type: convention
title: API Error Contract (Problem Details, Stable Codes)
description: Every WebAPI error is an RFC 9457 problem with a stable snake_case code, traceId and correlationId, applied centrally; how to add codes and which paths are covered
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
    - src/BackendProjectTemplate.WebAPI/Infrastructure/AuthenticationErrorCodes.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/AuthenticationProblemDetails.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/GlobalExceptionHandler.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/CurrentActorMiddleware.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/RateLimiting/ServiceCollectionExtensions.cs
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/ApiErrors/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Infrastructure/ApiErrors/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.WebAPI/Infrastructure/ApiErrors/ApiProblemDetailsEnricher.cs
    - kind: file
      path: src/BackendProjectTemplate.WebAPI/Infrastructure/ApiErrors/ApiErrorCodes.cs
generated:
    at: "2026-12-05T00:00:00Z"
    by: agent
status: stable
---
## Contract

Every WebAPI error body is `application/problem+json` with `status`, `title`, a stable lower snake_case
`code`, `traceId` and `correlationId`. `type` is filled from ASP.NET Core's `ApiBehaviorOptions.ClientErrorMapping`
(RFC 9110 section links) and left absent otherwise. Never publish a project documentation URL as `type`.
Validation problems keep their `errors` dictionary unchanged and use `validation_failed`.

- `traceId` = `Activity.Current?.Id ?? HttpContext.TraceIdentifier` (ASP.NET Core default, W3C trace id).
- `correlationId` = `HttpContext.TraceIdentifier`, the same value `CurrentActorMiddleware` stores as
  `ICurrentActor.CorrelationId` (audit rows, outbox messages).
- HTTP status stays authoritative; `code` distinguishes actionable reasons. Clients branch on `code`, then
  status, never on `title`/`detail` text.

## Where it is applied (do not bypass)

`AddApiProblemDetails()` in `Infrastructure/ApiErrors/ServiceCollectionExtensions.cs` wires everything:

- `ApiProblemDetailsEnricher.Customize` is the `CustomizeProblemDetails` hook. On `IProblemDetailsService`
  writes (the response status is already >= 400) it applies the full contract. On MVC `ProblemDetailsFactory`
  calls (the action is still running, the response is still 200) it applies only status/type/title, because
  `ControllerBase.Problem(extensions: ...)` calls `Extensions.Add` after the factory returns and a
  pre-added `code` would throw a duplicate-key exception (500).
- `ProblemDetailsResultFilter` (`IAlwaysRunResultFilter`) completes every MVC `ObjectResult` whose value is
  `ProblemDetails`, including manually constructed `ValidationProblemDetails`, `AuthenticationProblemDetails`
  results and resource-filter short-circuits (step-up MFA).
- `ProblemDetailsAuthorizationResultHandler` delegates to the framework `AuthorizationMiddlewareResultHandler`
  first (status and `WWW-Authenticate` unchanged), then writes `authentication_required`,
  `invalid_access_token` (an `Authorization: Bearer` header was sent), `session_inactive` (403 with a failed
  `ActiveSessionRequirement`) or `forbidden`.
- `GlobalExceptionHandler` writes `internal_error`; `BadHttpRequestException` keeps its 4xx status; client
  cancellation (`OperationCanceledException` with `RequestAborted` cancelled) returns 499 with no body and
  is not marked as an error.

## Rules

- Never overwrite an existing `code`. Values in `AuthenticationErrorCodes` are published contract: do not
  rename or repurpose them.
- Add a specific code only for an explicit domain/result status. Put it in `ApiErrorCodes` (or
  `AuthenticationErrorCodes` for auth flows), attach it with
  `Problem(..., extensions: ApiProblem.Code(ApiErrorCodes.X))` or `AuthenticationProblemDetails.Create`, and
  document it in the code catalog. Never derive codes from message text.
- New controllers using `Problem(...)`, `ValidationProblemDetails`, `NotFound()`, and similar results get the
  contract automatically. Do not add per-controller error wrappers.
- Do not put exception messages, stack traces, SQL, tokens or PII in `detail`.
- Webhook receivers, downloads, redirects and success bodies are intentionally not problem responses.
- Known gaps: plain-string 4xx bodies (`NotFound("...")`, `Conflict("...")`, `BadRequest("...")`) in
  profile, provider, payment-provider, wallet-transaction and KYC controllers, and routing-level 404/405,
  are not problem responses yet.

## OpenAPI

`ApiProblemDetailsOpenApiDocumentTransformer` publishes the `ApiProblemDetails` schema and adds it as the
`default` `application/problem+json` response on every non-webhook operation.

## Tests

Integration tests in `tests/integration/.../ApiErrors/` assert the serialized contract through real HTTP via
`ProblemResponseAssertions.ShouldBeProblemAsync`. The 500 path uses the test-only `ApiErrorsTestController`,
added as an application part by that scenario only. It is never part of production code.

See [[observability]] for the Activity error-marking rule, and [[authentication]] and [[authorization]] for
the flows that emit authentication codes.
