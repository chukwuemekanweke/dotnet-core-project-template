# API Error Contract

Every WebAPI error response is an [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem document served as
`application/problem+json`, with a small set of stable extension members. This page is the contract clients
code against, and the rules backend code follows to produce it.

## Shape

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Subscription not found",
  "status": 404,
  "detail": "The subscription does not exist.",
  "code": "subscription_not_found",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "correlationId": "0HN8KQ3M2J1VB:00000001",
  "flowId": "019a8ef81b217c82b939d15c10773f13"
}
```

A validation problem adds `errors`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "code": "validation_failed",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "correlationId": "0HN8KQ3M2J1VB:00000002",
  "flowId": "checkout:step_2",
  "errors": {
    "PlanId": ["PlanId must not be an empty GUID."]
  }
}
```

| Member | Present | Meaning |
| --- | --- | --- |
| `status` | always | HTTP status. It always equals the response status code. |
| `title` | always | Short human-readable summary. Display only. |
| `code` | always | Stable lower `snake_case` machine-readable reason. Branch on this. |
| `correlationId` | always | The request id (`HttpContext.TraceIdentifier`). The same value is written to administrative audit rows, outbox messages and the RabbitMQ `correlation-id` header, and is the `correlation_id` span/log attribute. |
| `flowId` | always | The business workflow id. It is the request's `X-Flow-Id` value when that value is valid, otherwise a generated id. The response also carries it in the `X-Flow-Id` header. |
| `traceId` | when a trace is active | The 32-character lowercase hex W3C trace id, the id Tempo and Grafana search by. It is omitted, never faked, when no trace is active. |
| `type` | when known | The RFC 9110 section for the status, from ASP.NET Core's client error mapping. Omitted (`about:blank`) for statuses without a mapping, such as 423 and 429. Never a project documentation URL. Do not branch on it. |
| `detail` | usually | Safe human-readable explanation. Never exception messages, stack traces, SQL, tokens or personal data. Display only. |
| `errors` | on `validation_failed` | Field name to messages. |

Some authentication problems add endpoint-specific members, such as `email` and `retryAtUtc` on
`email_verification_required`. Those are documented with their endpoints.

## Client guidance

1. Branch on `code`.
2. Keep a fallback on the HTTP status for codes you do not recognise. Codes are additive: a new, more specific
   code can appear for an existing status.
3. Never parse `title`, `detail` or `errors` messages. They can be reworded at any time.
4. Show `correlationId` (and `traceId` when present) in support-facing error UI, so a report can be matched to
   logs, traces and audit rows.
5. Send `X-Flow-Id` on every request of a multi-step journey (checkout, onboarding, MFA). It must be at most
   128 characters of `A-Z a-z 0-9 . _ : -`. Any other value is replaced, so read the id back from the
   response rather than assuming it was kept.

## Code catalog

### Generic codes

Framework-level failures and statuses without a business reason use these codes.

| Status | Code | Emitted by |
| --- | --- | --- |
| 400 | `validation_failed` | FluentValidation, automatic model-state validation, model binding and malformed JSON (with `errors`). |
| 400 | `bad_request` | An unreadable request (`BadHttpRequestException`) or an empty 400. |
| 400 | `tenant_header_required` | A controller action was matched but `X-Tenant-Id` is missing or is not a GUID. |
| 401 | `authentication_required` | No credentials, or an action found no authenticated actor. |
| 403 | `forbidden` | The caller lacks the required role or permission. |
| 404 | `not_found` | No route matched, or an empty 404. |
| 405 | `method_not_allowed` | The route exists but not for this method. The `Allow` header lists the methods. |
| 406 | `not_acceptable` | No acceptable response format. |
| 409 | `conflict` | An empty 409. |
| 413 | `payload_too_large` | The request body exceeds the server limit. |
| 415 | `unsupported_media_type` | The request body's content type is not accepted. |
| 422 | `unprocessable_entity` | An empty 422. |
| 429 | `rate_limited` | A rate limit was hit. `Retry-After` gives the wait in seconds when known. |
| 500 | `internal_error` | An unexpected server failure. |
| 503 | `service_unavailable` | An empty 503. |
| other 4xx / 5xx | `client_error` / `server_error` | Any other empty error status. |

### Authentication and session codes

The values in `AuthenticationErrorCodes` are published contract and keep their existing statuses.

| Status | Code | When |
| --- | --- | --- |
| 401 | `invalid_access_token` | A bearer token was sent but rejected (expired, malformed, bad signature, wrong issuer or audience). |
| 401 | `invalid_credentials` | Password or Google sign-in failed. |
| 401 | `invalid_refresh_token` | Session refresh with an invalid, expired or inactive refresh token. |
| 401 | `invalid_google_credential` | The Google identity token was rejected. |
| 401 | `invalid_passkey` | Passkey sign-in assertion was rejected. |
| 401 | `invalid_two_factor_code` | The two-factor code was wrong. |
| 400 / 409 / 410 | `two_factor_challenge_invalid`, `two_factor_challenge_expired`, `two_factor_challenge_consumed`, `two_factor_challenge_exhausted` | The sign-in two-factor challenge cannot be used. |
| 400 / 409 / 410 | `google_flow_invalid`, `google_flow_expired`, `google_flow_consumed` | The Google sign-up flow cannot be used. |
| 403 | `session_inactive` | The token is valid but its session was revoked or expired, for example after logout. |
| 403 | `email_verification_required` | The email must be verified first. Carries `email` and `retryAtUtc`. |
| 403 | `passkey_tenant_mismatch` | The passkey belongs to another tenant. |
| 403 | `mfa_enrollment_required`, `mfa_verification_required` | A privileged action needs step-up MFA enrollment or proof. |
| 403 | `mfa_proof_expired`, `mfa_proof_invalid`, `mfa_proof_consumed`, `mfa_operation_mismatch` | The step-up MFA proof cannot be used for this request. |
| 400 / 401 | `mfa_verification_failed` | The step-up MFA verification code was rejected. `mfa_operation_mismatch` is also returned as 400 when the intended request in a verification call does not match the protected operation. |
| 404 | `user_not_found`, `session_not_found`, `passkey_not_found`, `email_not_found` | The referenced account resource does not exist (or is not the caller's). |
| 400 | `country_mismatch` | The sign-up country does not match the request origin. |
| 400 | `email_confirmation_failed` | Email confirmation failed. All failures share this code so the response does not reveal whether an account exists. |
| 400 | `invalid_otp` | A password-reset one-time code is wrong or expired. |
| 400 | `incorrect_current_password` | Password change with a wrong current password. |
| 400 | `invalid_passkey_registration` | The passkey registration response was rejected. |
| 409 | `email_already_registered`, `google_account_already_linked` | The account already exists or is already linked. |
| 409 | `two_factor_already_enabled`, `two_factor_not_enabled` | Two-factor setup is already in the requested state. |
| 409 | `passkey_already_registered`, `passkey_flow_consumed` | The passkey or ceremony was already used. |
| 410 | `passkey_flow_expired` | The passkey ceremony expired. |
| 423 | `account_locked` | The account is locked. |
| 429 | `rate_limited`, `mfa_verification_rate_limited` | Public authentication or step-up MFA verification rate limit. |

### Feature codes

| Area | Status | Code |
| --- | --- | --- |
| Subscriptions | 404 | `subscription_not_found`, `subscription_plan_not_found`, `subscription_purchase_not_found`, `billing_account_owner_not_found` |
| Subscriptions | 409 | `subscription_plan_code_conflict`, `subscription_entitlement_conflict`, `idempotency_key_reused`, `invalid_subscription_state`, `concurrency_conflict`, `purchase_fulfillment_not_blocked`, `purchase_payment_not_succeeded` |
| Subscriptions | 422 | `subscription_plan_inactive`, `owner_tenant_mismatch` |
| Reference data | 422 | `currency_not_found` |
| Payments | 404 | `payment_not_found`, `payment_provider_not_found`, `wallet_transaction_not_found` |
| Financial documents | 404 | `invoice_not_found`, `receipt_not_found` (also returned for a document the caller may not read) |
| Providers | 404 | `provider_not_found` |
| KYC | 400 | `kyc_profile_incomplete` |
| KYC | 404 | `kyc_verification_not_found` |
| KYC | 409 | `kyc_already_verified` |
| KYC | 503 | `kyc_provider_unavailable` |
| Profiles | 400 | `invalid_profile`, `unsupported_preference`, `invalid_avatar`, `avatar_upload_expired` |
| Profiles | 404 | `stakeholder_not_found`, `avatar_upload_not_found` |
| Profiles | 409 | `avatar_upload_changed` |
| Audit export | 422 | `verified_email_required` |
| Audit export | 403 | `audit_export_forbidden` |
| Audit export | 409 | `idempotency_key_reused` |
| Export | 404 | `export_not_found` |
| Export | 409 | `export_not_ready` |
| Export | 410 | `export_expired` |
| Export | 403 | `export_identity_changed`, `export_forbidden` |
| Admin users | 400 | `unknown_role` |
| Admin users | 403 | `admin_self_protection` |
| Admin users | 409 | `last_administrator`, `identity_operation_failed` |

## Headers

- `401` responses keep the scheme's `WWW-Authenticate` header (`Bearer`, plus `error="invalid_token"` when a
  token was rejected).
- `429` responses keep `Retry-After`, in seconds, when the limiter provides it.
- `405` responses keep `Allow`.
- Every response carries `X-Flow-Id`, including 500 responses.

## Framework errors

These failures happen outside controller code. Each boundary builds the problem with the same builder.

| Failure | Status and code |
| --- | --- |
| Invalid model state, failed binding, malformed JSON | 400 `validation_failed` |
| Missing or invalid `X-Tenant-Id` on a matched action | 400 `tenant_header_required` |
| Authorization challenge | 401 `authentication_required` or `invalid_access_token` |
| Authorization forbid | 403 `forbidden` or `session_inactive` |
| Step-up MFA filter rejection | 403 with the `mfa_*` codes above |
| Rate limiter rejection | 429 `rate_limited` or `mfa_verification_rate_limited` |
| Unmatched route, including an unsupported API version in the URL | 404 `not_found` |
| Wrong method for a route | 405 `method_not_allowed` |
| Unsupported request content type | 415 `unsupported_media_type` |
| Unreadable request (`BadHttpRequestException`, such as a body over the size limit) | its own 4xx status and generic code |
| Unhandled exception | 500 `internal_error` |

The tenant check only runs once routing has matched a controller action, so an unknown route or a wrong
method is reported as 404 or 405, not as a missing tenant. Provider webhook routes (`/api/v1/payments/webhooks/*`,
`/api/v1/email-notifications/webhooks/*` and `/api/v1/webhooks/kycaid`) are exempt, because providers do not
send `X-Tenant-Id`.

## What is not a problem response

These paths are intentionally excluded:

| Path | Response |
| --- | --- |
| `POST /api/v1/payments/webhooks/credo`, `POST /api/v1/payments/webhooks/bachs` | Plain-text `400`/`401` bodies for the provider, such as `Invalid signature`. |
| `POST /api/v1/email-notifications/webhooks/mailtrap` | Plain-text `400`/`401` bodies for Mailtrap. |
| `POST /api/v1/webhooks/kycaid` | Plain-text `400`/`401` bodies for KYCAID. |
| `POST /api/v1/payments/webhooks/safehaven` | `200` on success. It has no custom error bodies, so binding failures and unexpected payloads still get the standard 400 and 500 problems. |
| Success bodies, the audit CSV export download, redirects | Unchanged. |
| `/health`, `/health/readiness`, `/metrics`, `/openapi/*`, `/scalar` | Unchanged infrastructure endpoints. |
| A `HEAD` request that fails | Status only. A HEAD response has no body. |
| A request the client aborted | No body is written. ASP.NET Core records it as status 499 and does not log it as an error. |

Webhook receivers declare their plain-text responses in OpenAPI, so they are not listed with `ApiProblemDetails`.

## Correlation, trace and flow identifiers

The three identifiers are separate on purpose:

- `traceId` is the distributed trace (`Activity.TraceId`). It follows the request into the outbox publish span
  and the Consumer, so one trace links them. It is never the full `traceparent` / `Activity.Id`.
- `correlationId` is one request execution. `CurrentActorMiddleware` reads it from `HttpContext.TraceIdentifier`
  and hands it to `ICurrentActor`. Administrative audit rows and outbox messages store it, and the outbox
  dispatcher sends it as the RabbitMQ `correlation-id`. The WebAPI request span is tagged `correlation_id`.
- `flowId` is a business journey that can span several requests. It is resolved once per request, validated,
  stored on `ICurrentActor`, written to audit rows and command/event payloads, tagged as `flow.id` on the
  request span, and returned in `X-Flow-Id`.

An integration test pins the request id and checks that the problem `correlationId`, the audit row and the
outbox messages of the same request all carry it, together with the flow id.

## How it is implemented

Errors are built explicitly. Nothing changes a response after it has been produced.

- `ApiProblem` (`Infrastructure/ApiErrors/ApiProblem.cs`) is the only builder. Controllers return
  `ApiProblem.NotFound(HttpContext, SubscriptionErrorCodes.SubscriptionNotFound, "The subscription does not exist.")`,
  `ApiProblem.Validation(HttpContext, validation.ToValidationDictionary())`, `ApiProblem.Status(...)` for other
  statuses, and so on. A code is required, and the builder fills `type`, `title`, `traceId`, `correlationId`
  and `flowId`. Middleware and handlers use `ApiProblem.Create(...)` plus `ApiProblem.WriteAsync(...)`.
- `RequestIdentifiers` resolves the three identifiers, so problems, the current actor and telemetry use the
  same values.
- `AddApiProblemDetails()` sets `InvalidModelStateResponseFactory` to `ApiProblem.Validation`, turns off MVC
  client-error mapping, registers `GlobalExceptionHandler` and `ProblemDetailsAuthorizationResultHandler`.
- `UseApiStatusCodePages()` writes a generic problem for any error status that reached the end of the pipeline
  with no body (unmatched routes, 405, 415 and similar framework short-circuits).
- Codes live next to their feature (`SubscriptionErrorCodes`, `KycErrorCodes`, and so on). `ApiErrorCodes`
  keeps only generic codes, and `AuthenticationErrorCodes` keeps the published authentication codes.

To add an error: choose the status, add a constant to the feature's `*ErrorCodes` class, return the matching
`ApiProblem` helper with a safe `detail`, add the code to this catalog and cover it with a test. Do not derive
codes from exception or message text, and do not add wrappers or filters that rewrite responses.

## OpenAPI

The document publishes an `ApiProblemDetails` component schema. Every documented 4xx/5xx response of a
non-webhook operation is `application/problem+json` with that schema, and each such operation also lists it
as the `default` response. `code`, `correlationId` and `flowId` are required in the schema. `traceId` is
optional because it is omitted when no trace is active.

## Frontend migration

The frontend change is tracked in nextjs-project-template PR #70. Compared with the first version of this
contract and with older responses:

- `traceId` is now only the 32-character trace id, such as `4bf92f3577b34da6a3ce929d0e0e4736`. It used to be
  the full `00-<trace>-<span>-01` value. It can be absent, so treat it as optional.
- The request id that a 500 response used to put in `traceId` is in `correlationId`.
- `flowId` is new on every problem. Send `X-Flow-Id` to keep one id across a journey.
- Endpoints that returned a plain JSON string with a 4xx status (profile, provider, payment provider,
  wallet transaction, KYC) now return problems with feature codes.
- Empty 401, 403, 404, 405 and 415 responses now have problem bodies.
- Many 404/409/422 responses that used `not_found`, `conflict` or `unprocessable_entity` now carry a specific
  code, such as `subscription_not_found`. Keep the status fallback, and map the new codes where the UI
  should react differently.
- Validation is always `400` with `code: "validation_failed"` and an `errors` object keyed by field name.
  Idempotency-Key and subscription allocation input errors also use this shape.
- Purchase failures return fixed `detail` text instead of internal exception messages.
- Unknown routes no longer return `tenant_header_required` when `X-Tenant-Id` is missing.

## Security

- `detail` is fixed, reviewed text. Exception messages, SQL, connection strings, tokens and stack traces are
  never copied into a problem.
- Email confirmation returns `email_confirmation_failed` for every failure, so it does not reveal whether an
  account exists.
- An incoming `X-Flow-Id` that is too long, contains other characters or is sent more than once is replaced
  with a generated id before it reaches logs, spans, audit rows or messages.

[Documentation index](../../README.md#documentation)
