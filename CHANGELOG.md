# Changelog

## Unreleased

### Added

- Added `GET /api/v1/authentication/me/permissions` (BE-AUTH-02), returning the caller's Admin Portal eligibility, administrative roles and effective permissions from current Identity role membership. Customers get `200` with `false` and empty arrays. Unusable accounts get `401` and Identity failures get `500`, never an empty grant. Role changes apply without a new token, and responses are `no-store`.
- Added `GET /api/v1/reference-data/currencies`, an authenticated directory of every recognized currency with its authoritative `minorUnitExponent` (null when unknown).
- Added the `tenants.read` permission (Administrator, Finance Officer) so subscription analytics operators can use the tenant directory without allocation rights.
- Added isolated KeyPerFile production configuration and fail-closed secret validation for all four .NET hosts.
- Added DEVOPS-007 key manifests and a standalone production Compose contract.
- Added a startup guard that fails Production hosts when a configuration provider is registered after KeyPerFile.
- Added a standardized API error contract: every WebAPI problem response is built explicitly through `ApiProblem` and carries a stable `code`, `correlationId`, `flowId` and, when a trace is active, `traceId`. It is documented in `docs/architecture/api-error-contract.md` and as the OpenAPI `ApiProblemDetails` schema on every non-webhook error response.
- Added feature error codes for subscriptions, payments, providers, KYC, profiles, audit export, admin users and account resources, and problem bodies for unmatched routes (404), method mismatches (405) and unsupported media types (415).
- Added problem bodies to authorization challenge/forbid responses (`authentication_required`, `invalid_access_token`, `session_inactive`, `forbidden`) while keeping `WWW-Authenticate`.

### Changed

- Breaking: subscription analytics `summary.renewalSuccessRate` and `renewals.successRate` are now `null` instead of `0` when there are no terminal renewals.
- The admin tenant directory now accepts `tenants.read` or, for existing allocation callers, `subscriptions.allocate`.
- Restricted the template JWT signing key to Development and removed runtime GitHub credentials from local Compose services.
- Ran every local Compose host in the non-Production `Container` environment, with an overridable dev-only JWT key for WebAPI.
- Validated the JWT signing key length on WebAPI startup in every environment and rejected the Development key in Production.
- Made integration tests fail instead of skipping when Docker is unavailable.
- Required production secrets to be resolved from the KeyPerFile provider itself, so trailing newlines and DEVOPS-007 metadata files are handled consistently.
- Gave password sign-in, session refresh and passkey sign-in failures the existing authentication codes, and added `invalid_refresh_token`, `tenant_header_required`, `subscription_plan_code_conflict` and `currency_not_found`.
- Breaking: problem `traceId` is now the 32-character W3C trace id (`Activity.TraceId`) instead of the full `Activity.Id`, and is omitted when no trace is active. The request id is in `correlationId`.
- Breaking: profile, provider, payment-provider, wallet-transaction and KYC endpoints return problems instead of plain JSON strings, and many 404/409/422 responses now carry a specific code instead of `not_found`, `conflict` or `unprocessable_entity`.
- Returned `BadHttpRequestException` as its own 4xx status and left client-aborted requests to ASP.NET Core (499, not logged as a server error).
- Validated incoming `X-Flow-Id` (at most 128 characters of `A-Za-z0-9._:-`), returned `X-Flow-Id` on every response including 500s, and tagged WebAPI request spans with `correlation_id` and `flow.id`.
- Stopped the tenant header check from masking 404 and 405 responses: it now only runs for matched controller actions.
- Fixed KYCAID webhook callbacks being rejected with `tenant_header_required`: `/api/v1/webhooks/kycaid` is now exempt from the tenant header check like the other provider webhooks.

### Removed

- Removed the implicit problem enrichment (`CustomizeProblemDetails`, `ApiProblemDetailsEnricher`, `ProblemDetailsResultFilter` and `AuthenticationProblemDetails`).
