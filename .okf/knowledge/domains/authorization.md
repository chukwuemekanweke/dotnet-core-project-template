---
type: domain
title: Administrative Authorization Domain
description: Static roles and permissions, active-session-composed policies, deterministic Identity seeding, and first-administrator bootstrap
resource: okf://knowledge/domains/authorization
tags:
    - constraint
    - domain
    - authorization
    - identity
    - permissions
governance: constraint
code_refs:
    - src/BackendProjectTemplate.Domain/Common/Authorization/**
    - src/BackendProjectTemplate.Domain/Common/Authentication/StepUpMfa*
    - src/BackendProjectTemplate.Application/Authentication/Features/VerifyStepUpMfa/**
    - src/BackendProjectTemplate.Application/Authentication/Features/*AdminUser*/**
    - src/BackendProjectTemplate.Domain/Authentication/Administration/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/AdminUser*
    - src/BackendProjectTemplate.WebAPI/Features/Authentication/AdminUsers/**
    - src/BackendProjectTemplate.Infrastructure/Authorization/**
    - src/BackendProjectTemplate.Infrastructure/Authentication/ServiceCollectionExtensions.cs
    - src/BackendProjectTemplate.Infrastructure/Authentication/JwtTokenGenerator.cs
    - src/BackendProjectTemplate.Infrastructure/Authentication/RedisStepUpMfaProofStore.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/DatabaseInitializationExtensions.cs
    - src/BackendProjectTemplate.WebAPI/Features/Providers/ProvidersController.cs
    - src/BackendProjectTemplate.WebAPI/Features/Payments/Providers/PaymentProvidersController.cs
    - src/BackendProjectTemplate.WebAPI/Features/Payments/AdminPayments/Analytics/**
    - src/BackendProjectTemplate.WebAPI/Features/Kyc/AdminKyc/**
    - src/BackendProjectTemplate.WebAPI/Features/Subscriptions/AdminSubscriptions/AdminSubscriptionsController.cs
    - src/BackendProjectTemplate.WebAPI/Features/Subscriptions/AdminSubscriptionPlans/AdminSubscriptionPlansController.cs
    - src/BackendProjectTemplate.WebAPI/Features/Stakeholders/AdminTenants/**
    - src/BackendProjectTemplate.WebAPI/Features/Authentication/Security/StepUpMfaController.cs
    - src/BackendProjectTemplate.WebAPI/Infrastructure/StepUpMfa/**
    - src/BackendProjectTemplate.WebAPI/Features/Auditing/AdminAuditLogs/AdminAuditLogsController.cs
    - src/BackendProjectTemplate.Application/Authentication/Features/GetCurrentPermissions/**
    - src/BackendProjectTemplate.WebAPI/Features/Authentication/Permissions/**
    - tests/unit/BackendProjectTemplate.Domain.UnitTests/Authorization/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/Authentication/GetCurrentPermissions/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Features/Authentication/Permissions/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Authentication/Permissions/**
    - tests/unit/BackendProjectTemplate.Infrastructure.UnitTests/Authorization/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Authorization/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Stakeholders/AdminTenants/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Authentication/Security/StepUpMfa/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Domain/Common/Authorization/RolePermissionMappings.cs
generated:
    at: "2026-12-06T00:00:00Z"
    by: agent
status: stable
---
## Boundary

ASP.NET Core Identity roles and the existing `AppUser` are authoritative. Roles, permissions, and
role-to-permission mappings are static source-controlled catalogs; do not add runtime IAM CRUD, a
parallel admin identity, or an `IsAdmin` flag. Administrative role assignment may only change membership
in the four known roles; it never changes the role or permission catalogs.

## Evaluation

Permission policies require authentication plus both `ActiveSessionRequirement` and
`PermissionRequirement`. Compatibility policies listed in `PermissionPolicyNames.AnyPermissionPolicies`
replace the latter with `AnyPermissionRequirement` (holds any one of an ordered permission list, evaluated by
`AnyPermissionAuthorizationHandler` through `IUserPermissionService.HasAnyPermissionAsync` with the same
fail-closed rules; every listed permission must be registered). Use one only to keep existing callers working
while introducing a dedicated permission; satisfying it never implies any listed permission elsewhere. `IdentityUserPermissionService` resolves current server-side role membership
on every authorized request and evaluates `RolePermissionMappings`; JWT permission or role claims are
not authoritative. Access tokens still carry the user's Identity roles as `role` claims (resolved at
issue and refresh) because the admin portal BFF gates sign-in and navigation on them; they can lag a
role change by up to one access-token lifetime, so never use them for server-side authorization. Role additions/removals converge on the next request with no permission cache.
Unknown permissions, deleted/missing users, and dependency failures fail closed. Resource and tenant
authorization still applies independently.

`IUserPermissionService.GetEffectiveAuthorizationAsync` is the single resolution path, and both
`Has*PermissionAsync` methods are built on it. Do not add a second Identity membership query or a second
role mapping. It loads the `AppUser` by Identity user id (the token `sub`, never the stakeholder id). Missing,
deleted and administratively locked accounts return `AccountUnavailable`, which is not the same as `Resolved`
with empty lists. Only `ApplicationRoles.All` members count: unknown roles are dropped before
`RolePermissionMappings.ForRoles`. Both lists are ordinally sorted and distinct. Dependency failures throw.
Permission handlers catch them and deny, and other callers must let them reach `GlobalExceptionHandler`.

`GET /api/v1/authentication/me/permissions` (`CurrentPermissionsController`) exposes that result for the
caller only, for Admin Portal admission and navigation. It uses the JWT scheme and `RequireActiveSession`
only, with no permission policy and no step-up MFA, so customers get `200` with
`isAdminPortalEligible=false` and empty arrays. Eligibility means any of the four administrative roles. An
unavailable account returns 401 `authentication_required`, and an Identity failure returns 500
`internal_error`. Neither may become an empty `200`. Responses are `no-store` and nothing is cached. The
endpoint keeps the normal `X-Tenant-Id` requirement and has no tenant exclusion. Never add a user, stakeholder
or tenant parameter to it. It never replaces per-endpoint authorization.

All administrators are platform operators with global tenant scope. There are no tenant-scoped
administrators: an administrator's own `TenantId` never restricts the target of an authorized administrative
action, so never add an actor-tenant-equals-target-tenant check to admin endpoints. Target tenants are explicit
inputs; ownership checks (for example a stakeholder belonging to the target tenant) still apply, and audit
records keep the actor's tenant and the affected tenant separate (see [[administrative-audit]]).

Privileged administrative mutations additionally use `RequireStepUpMfa` with a stable operation from
`StepUpMfaOperations`. The resource filter runs after the existing authorization policies and before
MVC model binding, requires authenticator enrollment, fingerprints the method, registered operation,
versioned path, sorted query, and recursively property-sorted JSON body, and atomically consumes the
proof. Reads and customer-scoped mutations do not receive this requirement.

`POST /api/v1/authentication/security/step-up/verifications` accepts only Identity authenticator TOTP,
never recovery codes or passkeys. Proofs are opaque, last exactly two minutes, and bind AppUser,
stakeholder, active session, Identity security stamp, operation, and request fingerprint. Redis stores
only a SHA-256 token verifier and bound metadata; the Redis library's native atomic `GETDEL` operation
gives consume-once behavior across instances. Binding validation follows retrieval, so mismatches also
consume the one-time proof. Redis failure fails closed. A distributed replay marker prevents the same TOTP code
from issuing multiple proofs during the configured replay window. Security-stamp changes and session
revocation invalidate outstanding authorization.

## Persistence and bootstrap

Database initialization reconciles known Identity roles and their `permission` role claims under a
PostgreSQL transaction-scoped advisory lock. Reconciliation is idempotent, removes stale/duplicate
permission claims, preserves unrelated claims and user-role membership, and runs after EF migrations.
Initial Administrator bootstrap targets an existing verified user by GUID from privileged deployment
configuration. A role claim marker makes bootstrap globally one-time; recovery requires deliberate
removal of the marker through controlled database maintenance before rerunning the migrator. Production
bootstrap configuration is owned by `src/BackendProjectTemplate.DatabaseMigrator/appsettings.Production.json`;
WebAPI appsettings do not opt into administrator bootstrap.

CAF-BE-017 administrative user security mutations share a PostgreSQL transaction-scoped advisory lock.
Locking an Administrator and removing the Administrator role count usable (verified, non-deleted,
non-administratively-locked) administrators while that lock is held, preventing concurrent requests from
removing or locking the final usable Administrator. The bootstrap marker is never reset by these APIs.
Successful mutations, `AdministrativeSecurityAudit` creation and the unified `AdministrativeAudit` record
(see [[administrative-audit]]) commit in the same database transaction. Role assignments and removals that
actually change roles also write an `AdminRoleChanged` outbox event in that transaction, which emails the
affected user (see [[notifications]]).

## Current endpoint matrix

General provider activation requires `providers.manage` (Administrator only). Payment-provider
activation requires `payments.manage` (Administrator and FinanceOfficer); payment-provider listing on the
same controller requires `payments.read`, so policies are applied per action rather than at controller
level — never reintroduce a controller-level `payments.manage` that would make the read require it. Customer payment initiation
and stakeholder-owned wallet history are not administrative operations and retain their existing
active-session and resource scoping.

Administrative payment analytics requires the dedicated `payments.analytics.read` permission, granted
only to Administrator and FinanceOfficer. These read-only reports are cross-tenant by design and may be
narrowed with an explicit tenant filter; authorization is evaluated before any tenant-scoped cache read.

Administrative KYC list/detail/summary monitoring requires `kyc.read` and is cross-tenant by the same platform-admin
model; an explicit tenant filter narrows reporting but is not an authorization grant. These endpoints are
read-only and do not require step-up MFA.

Administrative subscriptions: list/detail and the full plan catalog require `subscriptions.read`
(Administrator, FinanceOfficer, SupportAgent); allocation requires `subscriptions.allocate`
(Administrator, FinanceOfficer); immediate/period-end cancellation and blocked-purchase fulfillment
retries require `subscriptions.manage` (Administrator, FinanceOfficer); plan create/update/activation
requires `subscriptions.plans.manage` (Administrator only). These endpoints are cross-tenant by design:
the target tenant is an explicit input, and permission policies — not the caller's own tenant — gate
access. Permissions are applied per action because one controller mixes permission levels.

The administrative tenant directory (`GET /api/v1/admin/tenants`) is used to pick an allocation target and the
subscription analytics `tenantId` filter. It uses the `TenantDirectoryRead` compatibility policy: the dedicated
`tenants.read` permission (Administrator, FinanceOfficer; every role holding `subscriptions.analytics.read` must
also hold it) or the legacy `subscriptions.allocate`. `tenants.read` grants lookup only, never allocation or
analytics, and `subscriptions.analytics.read` alone does not open the directory. It is read-only: active session
plus policy, no step-up MFA. The directory stays platform-wide and allocation-eligible only (soft-deleted tenants
excluded); do not widen it for historical analytics without a separate, explicitly read-only design.

Administrative subscription analytics requires the dedicated `subscriptions.analytics.read` permission,
granted only to Administrator and FinanceOfficer. Its five read-only endpoints are cross-tenant by design;
tenant and owner filters narrow the report but never grant access, and authorization completes before any
analytics cache lookup. The record drill-downs (`subscriptions`, `renewal-records`) add
`[Authorize(Policy = SubscriptionsRead)]` to the controller-level analytics policy, so they require both
permissions: aggregate access never grants record access.

Administrative invoice and receipt reads, PDF export requests/redemption, and invoice statistics require `financial-documents.read`,
which belongs to Administrator and FinanceOfficer. They are cross-tenant reads and omit step-up MFA.
A `tenantId` filter narrows the administrative result set. Customer document reads and PDF export requests/redemption
require `RequireActiveSession` and `RequireTenantMembership`. The middleware resolves the authenticated user's
stakeholder and rejects a mismatched `X-Tenant-Id`. The document query then enforces billing-account access for the
resolved stakeholder and tenant.

Financial-document exports persist an explicit customer or administrative context and target document tenant.
Customer scope repeats stakeholder identity, actor-tenant membership and billing-account access checks at request,
idempotency replay, Consumer generation/completion, notification, status and download. Administrative scope repeats
`financial-documents.read` at the same boundaries. Generic export ownership never replaces resource authorization.

Every mutation described above also requires its operation-specific step-up proof. The current stable
operation catalog covers general/payment provider activation, subscription allocation, both
administrative cancellation forms, fulfillment retry, and plan create/update/activation. A new
privileged mutation is incomplete until its operation contract, `RequireStepUpMfa` attribute, and proof
binding tests are added. Proof consumption precedes MVC validation and business execution, so validation
or execution failure requires a new proof; domain idempotency remains responsible for lost responses and
retries because Redis and PostgreSQL do not share a distributed transaction.

Administrative users: list/detail/current-role reads require `users.read`. Lock/unlock, revoke one/all
sessions, and assign/remove a role require `users.manage` plus operation-specific step-up proofs. Roles
are limited to `ApplicationRoles.All`; the APIs do not edit the catalog, permission mappings, or Identity
role claims. Request fingerprints bind the target AppUser, session or role path where applicable, and the
reason body. Account mutation resolves AppUser-to-Stakeholder relationships before session operations.
Administrative lock is dedicated AppUser state rather than failed-login lockout; locking rotates the
security stamp and revokes active sessions, while unlock never reactivates revoked sessions.

Administrative audit history requires `audit.read` (list) or the separate `audit.export` (CSV), both granted
only to Administrator. Holding a mutation permission never implies reading the audit journal. Both are
read-only, cross-tenant, active-session-checked and free of step-up MFA; `tenantId` narrows, never grants.

Administrative registration and active-user analytics require `users.analytics.read`, granted only to
Administrator. These read-only endpoints follow the platform cross-tenant model: an optional tenant filter
narrows data but does not grant access, and permission authorization completes before aggregate cache access.
