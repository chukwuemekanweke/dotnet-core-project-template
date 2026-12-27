---
type: domain
title: Subscriptions Domain
description: Provider-agnostic subscription plans, BillingAccount ownership, purchase correlation, administrative allocation, the one-entitlement-per-BillingAccount invariant, lifecycle periods, status history, and cancellation semantics
resource: okf://knowledge/domains/subscriptions
tags:
    - context
    - domain
    - subscriptions
    - billing
    - payments
    - lifecycle
sources:
    - resource: ""
generated:
    at: "2026-11-15T00:00:00Z"
    by: agent
status: stable
code_refs:
    - src/BackendProjectTemplate.Domain/Subscriptions/**
    - src/BackendProjectTemplate.Application/Subscriptions/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Subscription*.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_AddSubscriptionPlanPricesAndContent.cs
    - src/BackendProjectTemplate.DatabaseMigrator/Scripts/PostDeploy/0002.subscription-plans.postdeploy.sql
    - src/BackendProjectTemplate.Infrastructure/Persistence/SubscriptionLifecyclePersistence.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/SubscriptionEntitlementLock.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/SubscriptionAdministrationReadModelRepository.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/TenantDirectoryReadModelRepository.cs
    - src/BackendProjectTemplate.Domain/Stakeholders/ReadModels/*TenantDirectory*
    - src/BackendProjectTemplate.Application/Stakeholders/Features/ListAdminTenants/**
    - src/BackendProjectTemplate.WebAPI/Features/Stakeholders/AdminTenants/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/SubscriptionAnalyticsReadModelRepository.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Interceptors/SubscriptionConflictTranslationInterceptor.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_ImplementAdminSubscriptionManagement.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_HardenFinancialDocumentWorkflows.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/ValidateSubscriptionRenewalPayerAttribution.sql
    - src/BackendProjectTemplate.WebAPI/Features/Subscriptions/**
    - src/BackendProjectTemplate.Consumer/Payments/ActivateSubscriptionHandler.cs
    - src/BackendProjectTemplate.Consumer/Payments/UnsuccessfulPaymentConcludedHandler.cs
    - src/BackendProjectTemplate.DatabaseMigrator/Scripts/PostDeploy/0003.expire-unpaid-subscription-purchases.postdeploy.sql
    - src/BackendProjectTemplate.DatabaseMigrator/Scripts/PostDeploy/0004.fail-uninitiated-subscription-purchase-payments.postdeploy.sql
    - src/BackendProjectTemplate.Consumer/Subscriptions/**
    - src/BackendProjectTemplate.Contracts/Commands/Subscriptions/**
    - tests/unit/BackendProjectTemplate.Domain.UnitTests/Subscriptions/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/Subscriptions/**
    - tests/integration/BackendProjectTemplate.Consumer.IntegrationTests/Payments/ActivateSubscription/**
    - tests/integration/BackendProjectTemplate.Consumer.IntegrationTests/Subscriptions/**
    - tests/integration/BackendProjectTemplate.DatabaseMigrator.IntegrationTests/When_MigratingHistoricalRenewalPayers_Should.cs
    - tests/unit/BackendProjectTemplate.Consumer.UnitTests/Subscriptions/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Features/Subscriptions/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Subscriptions/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/Stakeholders/AdminTenants/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/Stakeholders/ListAdminTenants/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Features/Stakeholders/AdminTenants/**
governance: context
---

## Renewal payer evidence

A renewal captures the stakeholder and successful transaction associated with the paid period ending at its
boundary. Charging uses that transaction's identity fields. A recurring authorization can originate from an
earlier payment, provided that payment proves the same payer, tenant, account authorization, currency and
provider. Retries use the captured identity and the previous attempt's authorization. Reconciliation follows
the persisted attempt, payment and authorization. The tenant-scoped stakeholder foreign key restricts deletion.

Before deploying `HardenFinancialDocumentWorkflows`, run
`Migrations/ValidateSubscriptionRenewalPayerAttribution.sql` and inspect every non-null `ResolutionIssue`.
The migration uses the same query. A verified payment from the exact prior period, an attempt's linked consent
payment, or the renewal's own verified collection provides identity. Other attempts corroborate the payer.
Recipient owner IDs identify billing accounts,
and snapshot email addresses do not prove stakeholder identity. Resolve missing, conflicting or cross-scope
evidence through audited data repair before retrying deployment. The transaction aborts if any row is unresolved.
The preflight considers every renewal row, including soft-deleted history. Completed/deleted renewals may retain
soft-deleted authoritative payment, period, authorization or stakeholder evidence without restoring it for charging.
A live non-terminal renewal must instead resolve to a non-deleted source payment and stakeholder, and its current
unresolved/latest-retry attempt and authorization must remain queryable; otherwise preflight reports an operational
evidence issue for remediation. Query filters remain enabled in runtime code.
Stop old renewal writers before migrating because they cannot supply the new required payer fields. The
schema downgrade drops those fields and the plan-name snapshots and restores the prior void trigger.
A preview database that already applied the earlier PR version of this migration needs that build's
downgrade before it can apply the revised migration with the same identifier.
## Boundary

`BillingAccount` owns the commercial relationship, `Subscription` owns entitlement and lifecycle,
and `PaymentTransaction` owns money movement. A subscription always carries the same tenant as its
billing account and never has a direct stakeholder owner. Tenant-owned and stakeholder-owned billing
accounts can each own multiple subscriptions.

## Plans and money

A `SubscriptionPlan` is a package (for example Basic, Standard, Premium) in one currency. It offers one
`SubscriptionPlanPrice` per billing interval (unique `(PlanId, BillingInterval)`), so monthly and annual
pricing are the same plan, not separate plans; the price collection is auto-included whenever a plan loads.
Offered intervals can be added and repriced but never withdrawn, so existing subscriptions always resolve the
terms of their interval. `Subscription.BillingInterval` records the interval the subscription was bought or
granted on. Plans also carry optional card content (`Description`, ordered `Features` stored as `text[]`) that
never affects billing. Plan codes are normalized, stable and globally unique. Prices are actual currency
amounts (`decimal`, NGN 5,000.50 is `5000.50`) matching `PaymentTransaction.Amount`, limited to the plan
currency's decimal places (`SubscriptionPlanPricePrecision`; rejected, never rounded); floating-point money is not
used. Monthly and yearly periods use calendar arithmetic. The `0002.subscription-plans` post-deploy seed is
deterministic, idempotent and authoritative for the packages it lists (Basic, Standard, Premium with monthly
and annual prices); it deactivates the legacy single-interval `STARTER_MONTHLY`/`STARTER_YEARLY` plans without
deleting them. Updating a plan changes future purchases only: `SubscriptionPurchase` and
`SubscriptionPeriod` retain immutable code, amount, currency and interval snapshots.

## Purchase and fulfillment

The generic `/payments/initiate` flow accepts wallet top-ups only. Subscription purchases go through
`POST /subscriptions/purchases`, which takes a required `billingInterval`, resolves an active plan offering that
interval and the BillingAccount, derives price and
currency server-side, and saves the pending `PaymentTransaction`, pending `Subscription`, and
`SubscriptionPurchase` correlation before invoking the provider.
The correlation callback returns the persisted purchase id to payment initiation so hosted providers may put
it on intent-specific browser return URLs. This does not change settlement authority: the frontend uses the id
only with the owner-scoped purchase-status endpoint, while webhooks/reconciliation and asynchronous
fulfillment remain authoritative.

Verified `SuccessfulPaymentConfirmed` events retain the existing command/outbox/Consumer flow.
`ActivateSubscriptionHandler` distinguishes a `SubscriptionPurchase` from a durably correlated
`SubscriptionRenewalAttempt`. Initial activation requires matching tenant, amount, currency and
merchant reference, then atomically creates one period, records history, fulfills the purchase and
links the compatibility `SubscriptionActivation`. Renewal fulfillment validates the same ownership
and money invariants, creates exactly one period from the agreed period boundary (not settlement
time), marks the attempt/renewal fulfilled and schedules the next renewal.

## Lifecycle semantics

New purchases begin `Pending`; a paid or explicitly administrative activation transitions them to
`Active`. When the initial payment instead reaches a terminal non-success state (Failed, Cancelled, Expired, or an
uncredited Underpaid), payments publish `UnsuccessfulPaymentConcluded` and `UnsuccessfulPaymentConcludedHandler`
re-reads the payment and moves the still-Pending subscription straight to `Expired`
(`initial_payment_unsuccessful` history, no period, never entitled). Without this the abandoned Pending row stays
the BillingAccount's current subscription and blocks a new purchase. The idempotent
`0003.expire-unpaid-subscription-purchases` post-deploy script backfills rows that predate or missed the event.
The event is also published for wallet top-ups that Failed, solely to email the payer; the handler ignores
them for subscription release.
`0004.fail-uninitiated-subscription-purchase-payments` fails purchase payments that are still `PendingInitiation` with
no provider reference an hour after creation (the request died before it could record the provider failure). It also
expires their subscriptions itself, because 0003 has already run in that deploy. Renewal payments have no purchase row
and are never touched. Administrative allocation creates no fake payment reference. Cancellation at period end
keeps the subscription active and entitlement intact through `CurrentPeriodEndUtc`, disables renewal,
clears `NextBillingAtUtc`, records an auditable lifecycle decision, and atomically schedules a
state-checked `ExpireSubscriptionCommand`. `NextBillingAtUtc` is the next charge-attempt date, not a
substitute for entitlement end.

Initial paid activation atomically schedules `RenewSubscriptionCommand` through the transactional
outbox. A durable `SubscriptionRenewal`, uniquely identified by `(SubscriptionId,
TargetPeriodStartUtc)`, snapshots the authoritative period boundaries, price, currency and interval;
`SubscriptionRenewalAttempt` is a separate financial-attempt identity. Consumers always re-read the
subscription and treat stale renewal, reminder and expiry commands as no-ops. Renewal reminders flow
through the generic notification command/outbox path and are sequence-deduplicated on the renewal.
`SubscriptionRenewal.CollectionDeadlineUtc` (target period start + grace period, fixed at creation) is when
collection stops, expiry is scheduled and the renewal invoice falls due; retries past it exhaust the renewal.
Expiry exhausts a non-terminal renewal but never while an attempt is unresolved, and renewal creation, exhaustion
and cancellation send financial-document commands (see `domains/financial-documents`).

The persisted deadline is the authoritative inclusive stop boundary: no new attempt may begin at or after it.
Legacy rows without a persisted value retain the compatibility boundary `TargetPeriodStartUtc + GracePeriod`;
handlers and the aggregate use that fallback without rewriting history or invoice due dates. Delayed initial and
retry commands still request state-checked subscription expiry, even when collection is already closed. A terminal
renewal is never reopened, and a succeeded or unresolved attempt is never exhausted merely because time elapsed.

The Bachs adapter exposes the provider-agnostic recurring-charge boundary for NGN and USD. A renewal
attempt and normal `PaymentTransaction` are saved before the provider call, including a stable key
`renewal-{RenewalId}-{AttemptNumber}`. Duplicate commands cannot create another attempt while one is
pending, submitted or unknown. Immediate success uses the standard successful-payment event;
confirmed failure schedules bounded backoff retries; processing or transport ambiguity preserves the
same attempt/key and schedules `ReconcileSubscriptionRenewalCommand`. Reconciliation retrieves a
known charge or repeats the exact idempotent request when submission timed out, but only while collection remains
open. After the deadline, a provider reference may still be used for read-only verification and authoritative late
success is preserved. Without a provider reference, Bachs has no read-only merchant/idempotency lookup, so the
attempt remains `AwaitingReconciliation` with an operational error instead of replaying `ChargeAsync`, fabricating
a failure, voiding the invoice or entering a high-frequency retry loop. Conditional reminders
and grace expiry remain scheduled state-checked commands. Missing, pending, revoked, expired,
wrong-currency or unsupported-provider authorization fails closed as `AwaitingAuthorization`; a paid
initial subscription remains entitled even if saved-card setup never completes.

Proration, upgrades, downgrades, refunds, ownership transfers and automatic complimentary renewal remain
outside this domain version.

## One active entitlement per BillingAccount

`Subscription.EntitlementStartUtc`/`EntitlementEndUtc` form a half-open window `[start, end)`; a NULL end
is open-ended and is used only by paid subscriptions that are still auto-renewing (cancel-at-period-end
closes it to `CurrentPeriodEndUtc`). Scheduled and Active subscriptions on the same `(TenantId,
BillingAccountId)` must never overlap, so an entitlement starting exactly at another's end is valid.
PostgreSQL enforces this with the `EX_Subscriptions_BillingAccountEntitlement` GiST exclusion constraint
(`btree_gist`, `tstzrange(..., '[)')`, filtered to Active/Scheduled) — the authoritative concurrent-write
guard. `OverlappingEntitlementSpecification` mirrors it for deterministic application checks.
`SubscriptionConflictTranslationInterceptor` translates the exclusion violation, the allocation
idempotency index, plan-code uniqueness and `Subscription` row-version conflicts into domain exceptions.
Lifecycle boundaries are normalized to microsecond precision (`SubscriptionTimestamps`) because scheduled
commands compare them by exact equality against `timestamptz` values.

Customer purchase initiation rejects (409) a BillingAccount that already holds a current or scheduled
entitlement. Entitlement-changing consumers (paid fulfillment, scheduled allocation activation) save their
own changes inside the handler: when PostgreSQL rejects the write because a concurrent, previously
uncommitted entitlement won, they call `IUnitOfWork.DiscardChanges()` and persist the compensating outcome
(blocked purchase, or allocation left Scheduled) in the same delivery, so correctness never depends on
broker redelivery. The base handler then records the inbox entry in a second save; redelivery remains safe
because every handler re-checks state. A verified payment that still cannot be fulfilled (conflict, or the subscription is no longer
Pending) is never activated and never redelivered forever: the payment stays Succeeded, the purchase is
marked `FulfillmentBlocked*`, and an administrator resolves the conflict then calls the
purchase-fulfillment retry endpoint, which re-enqueues `ActivateSubscriptionCommand` through the outbox
(refunds are out of scope). A renewal charge that succeeds after the subscription was cancelled marks the
renewal `FulfillmentBlocked` instead of extending entitlement. Non-renewing paid activations schedule
`ExpireSubscriptionCommand` at period end.

Customer purchase requests require a caller-stable UUID idempotency key. `SubscriptionPurchase.OperationId`
is unique per tenant and initiating stakeholder, while `RequestFingerprint` binds the key to plan, billing interval, provider,
BillingAccount owner type and auto-renewal choice. Exact replays return the original payment instructions, or
the `Failed` payment status (with a null `paymentMethodType` and no instruction fields) when the provider never
accepted the payment. The client must then drop the key and start a new purchase;
different payloads return 409, and the database constraint closes concurrent duplicate races before a second
provider call. Existing rows are backfilled with their purchase ids by the idempotency migration.

## Administrative allocation

`AllocateSubscription` grants a complimentary subscription to a tenant- or stakeholder-owned
BillingAccount resolved through `IBillingAccountResolver` (which validates that a stakeholder belongs to
the target tenant and may commit a new account before the allocation transaction; it runs before any
subscription state is tracked). Allocations always have `AutoRenew = false` (a request with
`AutoRenew: true` is rejected), carry no `PaymentTransaction`, `SubscriptionPurchase`, payment reference or
renewal, and record a period whose price is a nominal plan snapshot, not money collected. The allocation
window defaults to the chosen billing interval's calendar period from the start. `billingInterval` is optional
on allocation only when the plan offers a single interval; a multi-interval plan requires it (400 otherwise); an explicit `EndAtUtc` must be
later than the start; a start more than five minutes in the past is rejected.

The target tenant may be any eligible tenant, including the acting administrator's own: administrators have
global tenant scope and allocation never compares the actor's tenant with the target. A tenant is eligible
when it exists and is not soft-deleted (the resolver's `TenantByIdSpecification` read under the global
soft-delete filter); a missing or deleted tenant returns 404 `OwnerNotFound`, and a stakeholder from another
tenant returns 422 `OwnerTenantMismatch`.

Admin tools choose the tenant from the read-only tenant directory `GET /api/v1/admin/tenants`
(`tenants.read` or legacy `subscriptions.allocate`, see [[authorization]]; no step-up MFA). `TenantDirectoryReadModelRepository` projects only `Id` and `Name`
from the read context with the same soft-delete eligibility, applies a trimmed, LIKE-escaped `ILIKE`
"contains" search, and pages with an opaque `(Name, Id)` keyset cursor (`TenantDirectoryCursor`, separate
from the `(CreatedAtUtc, Id)` `CursorPagination` helper) ordered by `Name` then `Id`, so duplicate names page
without gaps or repeats. Limit 1-100 (default 20), search at most 200 characters; invalid input is 400.

`SubscriptionAllocation` is the immutable audit record (business `AllocationSource`: AdminAllocation,
Promotion, Migration, Trial — distinct from the technical `SubscriptionActivationSource`), holding the
reason, the authenticated actor, the window and a plan snapshot. Its `OperationId` is the caller's
idempotency key (unique) and equals the allocation period's `OperationId`; a duplicate request returns the
original allocation, including when a concurrent duplicate loses on either database constraint. Replay
is only accepted when the stored `RequestFingerprint` (SHA-256 of the full canonical request: tenant, owner
type, stakeholder, plan, requested window as sent, source and trimmed reason, timestamps normalized to
microseconds) matches; any material difference returns 409 `IdempotencyKeyReused`.
`SubscriptionStatusHistory.Details` stores administrator-supplied justification beside the stable
machine-readable `Reason` code.

Administrative allocation resolves the BillingAccount before opening its allocation transaction, then
`ISubscriptionEntitlementLock` acquires a transaction-scoped PostgreSQL advisory lock derived from the full
BillingAccount id. The handler repeats its idempotency lookup and performs the overlap check while holding that
lock, preventing concurrent exclusion-index inserts for the same account from deadlocking while preserving the
database exclusion constraint as the authoritative cross-workflow guard. A rejected save is rolled back and its
tracked state discarded before committed allocation state is reloaded.

An allocation starting now is Active immediately and schedules `ExpireSubscriptionCommand` at its end. A
future allocation is `Scheduled` (reserving its window under the exclusion constraint) and schedules
`ActivateAllocatedSubscriptionCommand` at its start. The consumer re-reads subscription and allocation,
requires matching tenant, BillingAccount and window and Scheduled status (otherwise a stale no-op),
re-schedules early deliveries, activates late deliveries from the agreed start (never extending the
grant) using the allocation's plan snapshot, lapses a command delivered after the whole window ended
straight from Scheduled to Expired (`scheduled_allocation_lapsed` history, no period, never Active) — plan deactivation after approval does not block activation —
and then schedules expiry. All of these commands set `TenantId` to the subscription's tenant, never the
administrator's.

## Cancellation

Period-end cancellation (customer or administrative) keeps the subscription Active through
`CurrentPeriodEndUtc`, disables renewal and schedules state-checked expiry; repeated requests are no-ops.
Immediate administrative cancellation is valid for Active and Scheduled subscriptions: status becomes
Cancelled, `EndedAtUtc`/`CancelledAtUtc` record the effective termination while `CurrentPeriodEndUtc`
keeps the originally granted boundary, the entitlement window closes, open (non-charging) renewals are
cancelled, and periods and payments are retained. Activation, renewal, reminder and expiry consumers all
re-check state, so stale commands cannot restore entitlement. Neither mode implies a refund.

Lifecycle changes also write `SendSubscriptionNotificationCommand` in the same transaction (activation,
allocation, cancellation, trial expiry); see the notifications concept for the email rules.

## Access

Administrative subscription analytics is exposed as five independent read-only endpoints under
`/api/v1/admin/subscriptions/analytics`: `summary`, `timeline`, `renewals`, `plans` and `statuses`, plus two
uncached record drill-downs, `subscriptions` (`metric`, `status`) and `renewal-records` (`outcome`), with
`(timestamp, id)` cursor paging and `totalCount`. Drill-downs must select members with the same named
predicates as the counts (`NewIn`, `CancellingAt`, `PastDueAt`, `LatestStatusAt`, `ActiveAt`, churn and
`TerminalRenewals` in `SubscriptionAnalyticsReadModelRepository`) so `totalCount` equals the figure; change a
metric definition there, once, and keep the reconciliation integration tests passing.
The inclusive UTC `DateOnly` range is converted to a half-open database range; summary state is sampled
at the final instant of the selected end date and timeline state at each bucket's capped final instant.
Filters support plan, BillingAccount owner type, tenant and currency (the plan's immutable currency, so
every endpoint selects the same subscriptions), and timeline intervals reuse the shared
`Day`/`Week`/`Month`/`Year` calendar utilities.

Analytics never derive history from mutable state (`Status`, `CurrentPeriodEndUtc`, renewal status). One
shared activity projection gives each subscription that was ever entitled an activation instant
(`max(EntitlementStartUtc, first period CreatedAtUtc)`) and an effective end
(`EntitlementEndUtc ?? EndedAtUtc`). The fallback is required because `End()` does not close the open-ended
window of an auto-renewing subscription (e.g. expiry after exhausted renewals). Entitlement windows are only
ever closed at the moment of cancellation/expiry, so the projection is historically accurate. Active means
`[activation, end)` covers the snapshot; never-entitled subscriptions (unpaid, lapsed or pre-start-cancelled)
are excluded from active, new and churn. New uses the activation instant. Churn occurs at the effective end
of an ended lifecycle when no other subscription of the same BillingAccount has an entitlement window
(with a persisted period) covering that instant. The replacement search deliberately ignores plan, owner and
currency filters, so plan switches are never churn in any slice. Cancellation-pending counts scheduled
cancellation decisions that remain entitled. Past-due means active while the latest paid period persisted
by the snapshot had already ended (renewal grace).

Successful and failed renewal KPIs count distinct terminal `Fulfilled` and `Exhausted` renewals by their
completion timestamps. `FulfillmentBlocked`, pending, charging, retrying and awaiting-reconciliation states
do not enter the terminal success-rate denominator; failed payment attempts are reported separately.
`summary.renewalSuccessRate` and `renewals.successRate` are `decimal?`: `null` (serialized as explicit JSON
null) when there is no terminal renewal, otherwise `AnalyticsMath.Percentage` (two decimals, to-even midpoint)
via `SubscriptionAnalyticsHandlerSupport.RenewalSuccessRate`. Do not change `AnalyticsMath` itself for this:
payment analytics still uses its zero-safe `0`.
Pending and awaiting-reconciliation counts are the current backlog, not range-dependent.

MRR uses, per active subscription, the single paid `SubscriptionPeriod` snapshot effective at the instant:
each period is effective from when it was persisted until the next paid period of that subscription was
persisted or entitlement ended. `PaidPurchase` and `PaidRenewal` are eligible regardless of `AutoRenew`;
nominal `AdministrativeAllocation` prices are excluded. `SubscriptionRevenueMath` is the only interval rule
(`MonthsPerInterval`: Monthly 1, Yearly 12; ARR = MRR × 12). The database sums prices per currency and
interval and the rule is applied to those sums, which is exact because it is linear. Values remain decimal
currency amounts without intermediate rounding, and revenue is always grouped by currency with no
conversion. Summary, timeline and plans share the activity projection so they reconcile (final bucket ==
summary). The timeline aggregates every series in PostgreSQL per UTC day as baseline + daily start/end
deltas and rolls days into buckets in memory, so it is bounded by the range (≤ 366 days) and never loads
history or queries per bucket. Revenue is never rounded per subscription or before ARR; JSON carries the
full `decimal` and display rounding (with the currency's `decimalPlaces`) is the client's job.
`CurrencyPrecision.TryFormat` rejects amounts beyond the currency's precision and is not an analytics
formatter. Endpoint-specific cache keys include every effective filter and use short TTLs,
Redis-failure fallback and keyed single-flight coordination.
Each Application query handler owns its endpoint's repository orchestration, calculations and response
mapping; only cache execution plus consistent date/filter and revenue normalization mechanics are shared,
so handlers remain complete vertical slices rather than pass-through wrappers around an analytics facade.

User-facing plan listing is anonymous (the host still resolves `X-Tenant-Id`) and exposes only active plans
with their per-interval `prices`, description and features. Provider discovery, purchase, purchase-status lookup, current-subscription lookup,
scheduled cancellation and cursor-paginated billing history (keyset on `CreatedAtUtc`, `PaymentTransactionId`)
require the active-session policy and derive
tenant/stakeholder identity from the authenticated actor. Provider discovery is scoped to the selected active
plan's currency, the actor's active country/currency mapping, enabled subscription configurations and active
providers; recurring capability is reported separately from initial-payment eligibility. Purchase status joins
payment settlement, purchase fulfillment and subscription lifecycle into a read-only normalized status without
adding domain states, and returns 404 outside the selected BillingAccount ownership context. Billing history
combines initial-purchase and renewal-attempt payments and applies the same ownership isolation. Both queries
also require the stakeholder to persist in the billing account's tenant, because `X-Tenant-Id` is client-supplied
(purchase, current-subscription and cancellation for tenant-owned accounts do not yet check this). Both return
nullable `invoiceId/invoiceNumber/receiptId/receiptNumber` of issued documents only (null until issued; a failed
renewal attempt references its renewal invoice but no receipt). Billing-history `amount`, like every other
contract amount, is an actual currency amount.

`GET /subscriptions/current` retains 404 for no pending/active subscription and now returns currency code, a
read-model `LifecycleStatus` (`PastDue` when an active entitlement crossed its paid boundary with a non-terminal
renewal), plus an explicit cancellation effective timestamp. `CurrentPeriodEndUtc` remains the entitlement boundary and
`NextBillingAtUtc` remains only the next charge-attempt date. Administrative
endpoints live under `api/v1/admin/subscriptions` and `api/v1/admin/subscription-plans`, target explicit
tenant/subscription ids, read the acting administrator only from the authenticated actor, and are
permission-guarded (see [[authorization]]). Listing uses `(CreatedAtUtc, Id)` cursor pagination over
projections; detail issues a fixed set of bounded queries and keeps financial history (purchase, payments,
renewals/attempts) separate from entitlement history (periods, status history, allocations). Plans are
never deleted; code and currency are immutable after creation, while name, description, features, interval
prices and newly offered intervals may change (a PUT replaces them and must keep every offered interval)
without affecting purchase, period, renewal or allocation snapshots. Deactivating a plan blocks new
purchases and allocations only.

Administrative allocation, immediate/period-end cancellation, fulfillment retry and plan create/update/
activation also stage an `AdministrativeAudit` record (target tenant = the subscription's tenant; plans are
global) in the same SaveChanges as the domain history, only on the changed path — replays, unchanged
updates and already-cancelled/scheduled requests record nothing. Plan and retry requests accept an optional
audit `reason`. Customer and Consumer lifecycle operations never record. See [[administrative-audit]].
