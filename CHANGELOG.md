# Changelog

## Unreleased

### Added

- Added `GET /api/v1/reference-data/currencies`, an authenticated directory of every recognized currency with its authoritative `minorUnitExponent` (null when unknown).
- Added the `tenants.read` permission (Administrator, Finance Officer) so subscription analytics operators can use the tenant directory without allocation rights.
- Added isolated KeyPerFile production configuration and fail-closed secret validation for all four .NET hosts.
- Added DEVOPS-007 key manifests and a standalone production Compose contract.
- Added a startup guard that fails Production hosts when a configuration provider is registered after KeyPerFile.

### Changed

- Breaking: subscription analytics `summary.renewalSuccessRate` and `renewals.successRate` are now `null` instead of `0` when there are no terminal renewals; the analytics cache version moved to `v2`.
- The admin tenant directory now accepts `tenants.read` or, for existing allocation callers, `subscriptions.allocate`.
- Restricted the template JWT signing key to Development and removed runtime GitHub credentials from local Compose services.
- Ran every local Compose host in the non-Production `Container` environment, with an overridable dev-only JWT key for WebAPI.
- Validated the JWT signing key length on WebAPI startup in every environment and rejected the Development key in Production.
- Made integration tests fail instead of skipping when Docker is unavailable.
- Required production secrets to be resolved from the KeyPerFile provider itself, so trailing newlines and DEVOPS-007 metadata files are handled consistently.
