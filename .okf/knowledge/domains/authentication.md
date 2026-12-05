---
type: domain
title: Authentication Domain
description: Sign-up/sign-in, passkeys, TOTP MFA, sessions, Google sign-in, password reset, revocation, and the ASP.NET Core Identity base
resource: okf://knowledge/domains/authentication
tags:
    - context
    - domain
    - authentication
    - identity
    - passkeys
    - webauthn
    - mfa
    - redis
    - sessions
governance: context
code_refs:
    - src/BackendProjectTemplate.Application/Authentication/**
    - src/BackendProjectTemplate.Domain/Authentication/**
    - src/BackendProjectTemplate.Domain/Common/Authentication/**
    - src/BackendProjectTemplate.Infrastructure/Authentication/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/AppDbContextBase.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/SecurityActivityReadModelRepository.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/ActiveSessionReadModelRepository.cs
    - src/BackendProjectTemplate.WebAPI/Features/Authentication/**
    - src/BackendProjectTemplate.WebAPI/Features/Stakeholders/SecurityActivity/**
    - src/BackendProjectTemplate.Consumer/Authentication/**
    - src/BackendProjectTemplate.Jobs/Authentication/**
    - src/BackendProjectTemplate.Contracts/Commands/Authentication/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/Authentication/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Features/Stakeholders/SecurityActivity/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Authentication/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Stakeholders/SecurityActivity/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Domain/Authentication/Entities/AuthenticationSession.cs
    - kind: file
      path: src/BackendProjectTemplate.Infrastructure/Authentication/PasskeyService.cs
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Scope

Sign-up (with email OTP confirmation), sign-in (including Google and passkey sign-in), session
lifecycle (list/refresh/logout/revoke-other/revoke-single sessions), password change/reset,
email-existence checks, authenticator-app MFA and recovery codes, passkey management,
security-activity recording/history and IP-address-location enrichment, and active-session/device management.

## Foundation

ASP.NET Core Identity is the authentication base (see [[dotnet-style]]) — do not reintroduce custom
password hashing, token issuance, credential checks, or WebAuthn cryptography when Identity already
covers the need. Sessions and refresh tokens are modeled as first-class domain entities
(`AuthenticationSession`, `AuthenticationRefreshToken`) alongside Identity rather than replacing
Identity's user/credential model.

## Authenticator MFA boundary

ASP.NET Core Identity owns the authenticator key, TOTP verification, two-factor enabled flag, and
hashed single-use recovery codes. The application does not maintain a parallel MFA user store or
implement TOTP cryptography.

Password, Google, and passkey first factors converge on a five-minute, five-attempt
`TwoFactorChallenge` stored server-side through Redis-backed `IJsonCache`. The client receives only a
cryptographically random opaque token. A challenge captures the user, stakeholder, tenant, original
authentication method, actor context, expiry, and original IP/user-agent needed for final session
creation. Cache take-and-remove plus terminal markers detects subsequent replay. A preceding Google
flow is consumed after the MFA challenge assumes continuation ownership.

For MFA-enabled users, first-factor success does not create an `AuthenticationSession`, issue tokens,
or publish `UserSignInSuccessful`; it returns `two_factor_required`.
`CompleteTwoFactorChallengeHandler` rechecks tenant, account, lockout, email confirmation, and MFA
state, verifies an Identity authenticator token or redeems an Identity recovery code, and only then
calls `AuthenticationSessionIssuer` and publishes normal sign-in success. Invalid proofs increment
Identity failed access and consume one challenge attempt.

MFA management uses the active-session policy. Setup reads/creates Identity's authenticator key without
replacing an in-progress key. Enrollment, recovery-code regeneration, and disable preserve the
initiating session and its refresh-token lifecycle while revoking every other active application
session; disable also resets the authenticator key. The initiating session id comes from the
authorized access token rather than the request body. Recovery codes are returned only when generated
and are never copied into application persistence or cache. Recovery-code input accepts Identity's
canonical `XXXXX-XXXXX` form as well as compact, spaced, or case-varied equivalents; invalid MFA
proofs return the stable `invalid_two_factor_code` problem code. Refresh-token rotation remains the
existing transparent session flow and never requests MFA again.

Privileged administrative step-up is separate from login MFA and never issues a session or JWT.
`VerifyStepUpMfaHandler` accepts only Identity authenticator TOTP for a registered administrative
operation, applies Identity failed-access/lockout handling, rejects reuse of the same TOTP through a
distributed Redis replay marker, and issues a two-minute user/session/operation/request-bound proof.
Recovery codes and passkeys cannot issue administrative authorization. Enrollment, recovery-code
regeneration, and disable explicitly rotate the Identity security stamp so outstanding step-up proofs
for the initiating session also become invalid; first-time enrollment remains possible without a
pre-existing step-up proof. See [[authorization]] for consumption and endpoint-binding rules.

## Google authentication continuation

Google authentication is a single entry point backed by a 5-10 minute Redis `IJsonCache` flow.
The flow binds the Google ID token to a cryptographically random nonce and stores the validated
`sub`, email, `email_verified`, hosted domain, tenant, continuation state and expiry server-side.
Flow data uses the existing cache take-and-remove operation before use, and terminal flows retain a
short consumed marker for replay detection.

`GoogleSignInHandler` returns one of four primary outcomes: a normal `AuthenticationSession` and
tokens for an existing `Google` external login with MFA disabled, `two_factor_required` for an
MFA-enabled linked account, `link_required` for a matching password account, or
`registration_required` for a new account. Matching email never links automatically.
`LinkGoogleAccountHandler` requires the existing password and uses Identity
failed-access/reset/lockout APIs before `AddLoginAsync`. Google registration consumes only validated
flow identity; Gmail and Workspace (`hd`) email is authoritative, while external-mailbox Google
accounts continue through normal email confirmation.
Because `AppUser` and active `Stakeholder` are one-to-one, authentication resolves a stakeholder by
`AppUserId`; Google flows then validate the resolved stakeholder's tenant explicitly instead of using
tenant identity as an additional stakeholder lookup key.
For that non-authoritative-email registration path, the `email_verification_required` 403 Problem
Details response includes the server-side flow `email` and the confirmation expiry as `retryAtUtc`;
clients must use this continuation metadata instead of asking the user to re-enter the Google email.
Password sign-in, session refresh and passkey sign-in failures carry the same stable codes as the Google
flow (`invalid_credentials`, `email_verification_required`, `account_locked`), and an invalid refresh token
returns `invalid_refresh_token`. Existing `AuthenticationErrorCodes` values and statuses are published
contract and must not be renamed. Account-resource failures have their own codes (`user_not_found`,
`session_not_found`, `passkey_not_found`, `email_not_found`, `email_already_registered`, `country_mismatch`,
`invalid_otp`, `incorrect_current_password`, `two_factor_already_enabled`/`two_factor_not_enabled`,
`passkey_*`); email confirmation collapses every failure into `email_confirmation_failed` so it never reveals
whether an account exists. Authorization challenge/forbid bodies use `authentication_required`,
`invalid_access_token`, `session_inactive` or `forbidden`. See [[api-error-contract]].

## Active-session and security-activity location display

Both `GET /sessions` (active sessions) and security-activity history expose the relevant IP address plus
coarse `City`/`State`/`Country` fields, but neither endpoint calls a geolocation provider itself.
Location is resolved centrally per unique IP value and periodically refreshed when stale by
`Jobs.Authentication.IpAddressLocationEnrichmentProcessor` (batched, via
`IIpGeolocationService`/`IIpGeolocationProvider`), and persisted on the shared `IpAddress`/
`IpAddressLocation` aggregate (`IsCurrentLocation` marks the live row; see [[persistence]]). Both
read endpoints are dedicated `AppReadDbContext`-backed read-model repositories
(`ISecurityActivityReadModelRepository`/`SecurityActivityReadModelRepository`,
`IActiveSessionReadModelRepository`/`ActiveSessionReadModelRepository`) that LEFT JOIN against that
shared location data in a single query — never re-resolving or re-calling a provider per request, and
never per-row (no N+1). `ActiveSessionReadModelRepository` joins on `AuthenticationSession.LastIpAddressId`
filtered to `IsCurrentLocation`, so a session's displayed location always reflects the current
resolution for its last-seen IP. `IAuthenticationSessionService.ListActiveAsync` (the aggregate/
specification-backed listing used by session revocation) is untouched by this and stays separate from
the read-model path used for display.
An IP that fails to resolve (private/loopback/local, or an unresponsive provider) degrades to
`null` City/State/Country on the affected sessions/activities; it never fails the request.
## Security activity

`SecurityActivity` (CLR rename of the former `LoginActivity`; the table intentionally stays
`authentication.LoginActivities` per expand/contract) records per-stakeholder security events with IP,
location and parsed device: `InitialLogin`, `TokenRefresh`, `FailedSignIn` (with `FailureReason`), and the
account-security changes `PasskeyAdded`, `PasskeyRemoved`, `TwoFactorEnabled`, `TwoFactorDisabled`,
`TwoFactorRecoveryCodesRegenerated`, `PasswordChanged`. Rows are only written by Consumer handlers:
`UserSignInSuccessful`, `UserAccessTokenRefreshed`, `UserSignInFailed` (only when the failure resolves to a
known stakeholder) and `UserSecurityActivityOccurred` (string `UserSecurityActivityTypes` mapped to the
enum; unknown types are non-transient failures). Application handlers for passkey add/remove, MFA
enable/disable/regeneration and password change publish `UserSecurityActivityOccurred` through the outbox
after success, so their commands carry the request IP address and user agent. A wrong MFA/recovery code at
the challenge step publishes `UserSignInFailed` with `invalid_two_factor_code`; the Consumer must not
increment Identity failed access for that reason because the request path already did.

`GET /api/v1/stakeholders/me/security-activity` returns every type except `TokenRefresh`, which stays
persisted for internal audit/telemetry and is filtered before ordering and cursor pagination.

## Shared authentication architecture

- Password, Google, and passkey primary authentication all resolve the same `AppUser` and `Stakeholder` and issue credentials only through `AuthenticationSessionIssuer`.
- Successful primary authentication publishes `UserSignInSuccessful`; failed account eligibility checks
  publish `UserSignInFailed`. The Consumer remains responsible for security-activity post-processing and
  records the successful sign-in as qualifying daily user activity through [[user-activity]].
- TOTP MFA is an independent second factor. Primary methods start `ITwoFactorChallengeService` with their `AuthenticationMethod`; `CompleteTwoFactorChallengeHandler` is the only continuation that issues the session after MFA succeeds.
- Account eligibility is consistent across primary methods: reject deleted, locked, unverified, and
  cross-tenant accounts before session issuance. MFA completion re-resolves the user and stakeholder
  and repeats deletion, tenant, lockout, and email-verification checks before issuing a session.
- Administrative lock is persistent AppUser state distinct from temporary Identity failed-login lockout.
  `IAuthenticationIdentityService.IsLockedOutAsync` composes both states, so password, Google, passkey,
  MFA continuation, and refresh paths reject administratively locked users. Administrative locking also
  rotates the security stamp and revokes all sessions resolved through the user's stakeholder record;
  unlocking restores sign-in eligibility but never reactivates those sessions.

## Native passkeys

- `PasskeyService` wraps .NET 10 `IPasskeyHandler<AppUser>` for WebAuthn options and cryptographic validation. Never implement WebAuthn cryptography or store private keys.
- `UserManager<AppUser>` owns credential lookup and persistence. Assertion verification returns the
  updated `UserPasskeyInfo` without persisting it; the application verifies stakeholder tenant
  ownership and soft-deletion state, then persists the returned state before continuing to MFA or
  session issuance so counters and backup flags remain current without cross-tenant mutation.
- Identity store schema version 3 is enabled. Passkeys are stored in `authentication.UserPasskeys`; the credential ID is the primary key and native `IdentityPasskeyData` is stored as PostgreSQL `jsonb`.
- Passkey registration and assertion state is server-side in Redis through `IJsonCache`.
  Flow tokens are random, short-lived, tenant-bound, and consumed atomically with `GetAndRemoveAsync`;
  consumed markers distinguish replay from unknown flows.
- Registration flows are additionally bound to app-user and stakeholder IDs. Credential management always resolves the authenticated user's own Identity passkey collection.

## Configuration and HTTP contract

- `Authentication:Passkeys` configures relying-party ID/name, exact allowed origins, challenge lifetime, and browser authenticator timeout.
- Origins must be exact HTTPS origins, except loopback origins allowed for local development. Wildcards, paths, queries, and fragments are invalid.
- Authenticated endpoints create/complete registrations and list/rename/remove credentials.
  Anonymous endpoints create and complete discoverable-credential authentication flows;
  all flows remain tenant-bound through the validated request tenant context.
- Browser credential payloads are accepted and returned as JSON objects. Do not log credential JSON, challenge state, flow tokens, access tokens, or refresh tokens.

## Cross-cutting

- Sign-up, email confirmation, and access-token refresh publish `Contracts` events (`UserCreated`, `UserEmailConfirmed`, `UserAccessTokenRefreshed`, `UserSignInSuccessful`, `UserSignInFailed`, `UserSecurityActivityOccurred`) through
  the outbox — see [[async-processing]]. `Consumer` handlers react to these (e.g. IP-location enrichment, welcome email).
- Follows the standard [[vertical-slices]] feature-folder shape and the [[unit-testing]]/[[integration-testing]] conventions.
