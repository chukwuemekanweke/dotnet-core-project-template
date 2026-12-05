# API Error Contract

Every WebAPI error response is an [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem document served as
`application/problem+json`, with a small set of stable extension members. This page is the contract clients
should code against.

## Shape

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "detail": "Optional safe explanation.",
  "code": "validation_failed",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "correlationId": "0HN8KQ3M2J1VB:00000001",
  "errors": {
    "PlanId": ["PlanId must not be an empty GUID."]
  }
}
```

| Member | Always present | Meaning |
| --- | --- | --- |
| `status` | yes | HTTP status. It stays authoritative for the transport class (4xx vs 5xx, retryability). |
| `title` | yes | Short human-readable summary. Display only. |
| `code` | yes | Stable lower `snake_case` machine-readable reason. Branch on this. |
| `traceId` | yes | W3C trace context id of the request (`Activity.Id`), falling back to the request id when no activity exists. Use it to find the trace and logs. |
| `correlationId` | yes | The request's `HttpContext.TraceIdentifier`. This is the value recorded as the correlation id on administrative audit rows and outbox messages. |
| `type` | when known | The RFC 9110 section for the status, taken from ASP.NET Core's client error mapping. It is omitted (meaning `about:blank`) for statuses without a mapping, such as 423 and 429. It is never a project documentation URL. Do not branch on it. |
| `detail` | usually | Safe human-readable explanation. It never includes exception messages, stack traces, SQL, tokens or personal data. Display only. |
| `errors` | on `validation_failed` | Field name to messages. Field names and messages are unchanged from before this contract. |

Endpoint-specific extension members, such as `retryAtUtc` or `email` on some authentication problems, are
unchanged.

## Client guidance

1. If `code` is present, branch on `code`.
2. Otherwise fall back to the HTTP status.
3. Never parse `title`, `detail` or `errors` messages to decide behavior. They can be reworded at any time.
4. Show `traceId` (or `correlationId`) in support-facing error UI so a report can be matched to telemetry.

Codes are additive. New specific codes can appear for an existing status, so always keep a status-based
fallback for codes you do not recognise.

## Code catalog

### Generic codes

These are applied centrally when an endpoint does not set a specific code.

| Status | Code |
| --- | --- |
| 400 with field `errors` | `validation_failed` (explicit FluentValidation, automatic model-state validation, model binding and malformed JSON) |
| 400 | `bad_request` |
| 401 | `authentication_required` |
| 403 | `forbidden` |
| 404 | `not_found` |
| 405 | `method_not_allowed` |
| 406 | `not_acceptable` |
| 409 | `conflict` |
| 410 | `gone` |
| 413 | `payload_too_large` |
| 415 | `unsupported_media_type` |
| 422 with field `errors` | `validation_failed` |
| 422 | `unprocessable_entity` |
| 423 | `locked` |
| 429 | `rate_limited` |
| other 4xx | `client_error` |
| 500 | `internal_error` |
| 503 | `service_unavailable` |
| other 5xx | `server_error` |

### Specific codes

| Status | Code | When |
| --- | --- | --- |
| 400 | `tenant_header_required` | The `X-Tenant-Id` header is missing or is not a GUID. |
| 401 | `invalid_access_token` | A bearer token was sent but rejected (expired, malformed, bad signature, wrong issuer or audience). Refresh or sign in again. |
| 403 | `session_inactive` | The token is valid but its session was revoked or has expired, for example after logout. Sign in again. The status stays 403. |
| 409 | `subscription_plan_code_conflict` | Creating a subscription plan whose code already exists. |
| 422 | `currency_not_found` | Creating a subscription plan with an unknown currency. |
| 401 | `invalid_refresh_token` | Session refresh with an invalid, expired or inactive refresh token. |
| 401 | `invalid_credentials` | Password sign-in failed. This now matches the Google flow. |
| 403 | `email_verification_required` | Password sign-in, session refresh or passkey sign-in before the email is verified. |
| 423 | `account_locked` | Password sign-in, session refresh or passkey sign-in while the account is locked. |
| 429 | `mfa_verification_rate_limited` | Rate limit on step-up MFA verification endpoints. |

All earlier authentication codes in `AuthenticationErrorCodes` (Google flow, two-factor challenge, step-up
MFA proof, `rate_limited`, and others) keep their existing values and statuses.

Subscription analytics validation (summary, timeline, renewals, plans, statuses) returns `400` with
`validation_failed` and the existing `errors` field names and messages. Malformed query values (for example
`from=not-a-date`) also return `validation_failed`, keyed by the parameter name.

## Headers

- `401` responses keep the scheme's `WWW-Authenticate` header (`Bearer`, plus `error="invalid_token"` when
  a token was rejected).
- `429` responses keep `Retry-After`, in seconds, when the limiter provides it.
- `X-Flow-Id` behaviour is unchanged.
- Content negotiation is unchanged. Problem bodies written by middleware respect `Accept`; MVC results use
  the normal output formatters.

## What is not a problem response

These paths are intentionally left as they are:

- Success bodies, file downloads (for example the audit CSV export), redirects and `/health`.
- Provider webhook receivers, which answer providers with plain bodies (for example `"Invalid signature"`).
- A small number of legacy endpoints that return a plain JSON string with a 4xx status:
  `NotFound("...")`, `Conflict("...")` and `BadRequest("...")` in the profile, provider, payment-provider,
  wallet-transaction and KYC controllers, plus the KYC `503`. Clients should fall back to the status for
  these until they are migrated.
- Unmatched routes (404) and method mismatches resolved by routing (405) are not covered. They keep the
  framework's default empty response.
- A request the client cancelled gets status 499 and no body. It is not logged as an error.

## How it is implemented

All wiring is in `src/BackendProjectTemplate.WebAPI/Infrastructure/ApiErrors/` and registered by
`AddApiProblemDetails()`:

- `ApiProblemDetailsEnricher` adds `status`, `type`, `title`, `code`, `traceId` and `correlationId`
  without overwriting anything an endpoint already set. It runs from `ProblemDetailsOptions.CustomizeProblemDetails`.
  That hook covers `IProblemDetailsService` writes from the exception handler, tenant middleware, rate
  limiter and authorization result handler.
- `ProblemDetailsResultFilter` (an `IAlwaysRunResultFilter`) completes every MVC `ObjectResult` whose
  value is a `ProblemDetails`. That covers `Problem()`, `BadRequest(new ValidationProblemDetails(...))`,
  `Conflict(new ProblemDetails { ... })`, client-error mapping such as `NotFound()`, automatic model-state
  responses, `AuthenticationProblemDetails` results, and step-up MFA resource-filter rejections.
- `ProblemDetailsAuthorizationResultHandler` runs the framework challenge/forbid first, so the status and
  `WWW-Authenticate` header are unchanged, then writes the problem body.
- `GlobalExceptionHandler` writes `internal_error` for unexpected exceptions. It keeps marking the
  `Activity` as errored and recording the exception. It maps `BadHttpRequestException` to its own 4xx
  status and treats client cancellation as 499 with no body.

New controllers get the contract automatically when they use the existing conventions (`Problem(...)`,
`ValidationProblemDetails`, `NotFound()`, and so on). To set a specific code, pass
`extensions: ApiProblem.Code(ApiErrorCodes.X)` to `Problem(...)`, and add the code to `ApiErrorCodes` and
to this catalog.

## OpenAPI

The document publishes an `ApiProblemDetails` component schema. Every operation except webhook receivers
lists it as the `default` response with media type `application/problem+json`.

## Compatibility

- HTTP statuses, titles, details, validation field names and messages are unchanged.
- Bodies that already had a `code` keep it.
- New fields: `code` (where missing), `traceId` (where missing) and `correlationId`. `type` and `title` are
  filled where they were missing. Clients that ignore unknown JSON members are unaffected.
- The 500 response's `traceId` now uses the same W3C trace id as every other problem response. Before
  this change it held the request id, which is still available as `correlationId`.
- 401 and 403 responses from authorization used to have empty bodies. They now carry problem bodies.
