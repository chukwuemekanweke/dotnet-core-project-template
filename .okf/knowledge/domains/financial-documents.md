---
type: domain
title: Financial Documents Domain
description: Invoice and receipt aggregates and their customer/admin read API - verified source chains, settlement only by the source payment, automatic outbox-driven issuance for subscriptions and wallet funding, one original receipt per payment, decimal document money limits, EF and PostgreSQL-trigger immutability, transactional numbering and conflict recovery
resource: okf://knowledge/domains/financial-documents
tags:
    - constraint
    - domain
    - financial-documents
    - invoices
    - receipts
    - payments
    - persistence
sources:
    - resource: ""
generated:
    at: "2026-12-11T00:00:00Z"
    by: agent
status: stable
code_refs:
    - src/BackendProjectTemplate.Domain/FinancialDocuments/**
    - src/BackendProjectTemplate.Domain/Payments/Specifications/BillingAccountByTenantAndIdSpecification.cs
    - src/BackendProjectTemplate.Domain/Payments/Specifications/PaymentTransactionByTenantAndIdSpecification.cs
    - src/BackendProjectTemplate.Domain/Subscriptions/Specifications/SubscriptionPurchaseByTenant*.cs
    - src/BackendProjectTemplate.Domain/Subscriptions/Specifications/SubscriptionRenewal*.cs
    - src/BackendProjectTemplate.Application/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/FinancialDocumentNumberAllocator.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Interceptors/FinancialDocument*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/FinancialDocument*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Invoice*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Receipt*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/PaymentTransactionConfiguration.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/SubscriptionPurchaseConfiguration.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_AddFinancialDocumentsDomain.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_IntegrateFinancialDocumentWorkflows.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_AddFinancialDocumentReconciliationRequests.cs
    - src/BackendProjectTemplate.Consumer/FinancialDocuments/**
    - src/BackendProjectTemplate.Jobs/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/FinancialDocumentReconciliationReadModelRepository.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/FinancialDocumentReadModelRepository.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/CustomerBillingAccountAccess.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/PaymentFinancialDocumentReferences.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_AddFinancialDocumentReadIndexes.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_HardenFinancialDocumentWorkflows.cs
    - src/BackendProjectTemplate.WebAPI/Features/FinancialDocuments/**
    - tests/unit/BackendProjectTemplate.WebAPI.UnitTests/Features/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/TenantFinancialDocumentSettingsConfiguration.cs
    - src/BackendProjectTemplate.Domain/Subscriptions/Entities/SubscriptionRenewal.cs
    - tests/unit/BackendProjectTemplate.Domain.UnitTests/FinancialDocuments/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/FinancialDocuments/**
    - tests/unit/BackendProjectTemplate.Jobs.UnitTests/FinancialDocuments/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/FinancialDocuments/**
    - tests/integration/BackendProjectTemplate.DatabaseMigrator.IntegrationTests/When_RunningMigrator_WithDatabaseBeforeFinancialDocuments*.cs
governance: constraint
---
## Boundary and evidence

`Invoice` and `Receipt` are separate aggregates that keep immutable issuer, recipient, currency, source and
amount snapshots. The tenant-scoped `BillingAccount` is the commercial owner. Never rebuild a document from current
payment, subscription, plan or stakeholder data.

Only `VerifiedSettlementEvidence.FromSucceededPayment(payment, currency, billingAccount, purchase?, renewal?)` bridges a
persisted `Succeeded` payment (with a server-recorded `CompletedAtUtc`) into settlement or receipt issuance. It
proves tenant, account and currency, and that the wallet top-up stakeholder owns the stakeholder account, or that
the subscription payment matches its persisted purchase (account, currency, amount, initiating stakeholder) or a
persisted payment attempt belonging to the attributed renewal. Never fabricate a purchase for renewals. Never accept a client
status, raw webhook, redirect or client-named invoice as truth.

## Sources and settlement

Invoice sources are `SubscriptionPurchase` (1) and `SubscriptionRenewal` (5). `PaymentTransaction` (2) is a
receipt-only source, and value 3 (`WalletFunding`) is retired. Prove sources with
`Application/FinancialDocuments/Sources/InvoiceSourceVerifier` (tenant-scoped specifications) before creating a
draft and again before allocating a number. Do not add a source type without a verifier branch, an aggregate
attribution factory, a check-constraint update and composite foreign keys. `ExternalBusinessOperation` (4) remains
a schema value but is rejected by the verifier and workflow integrity trigger until a trusted operation exists.

A subscription invoice's grand total must equal its purchase or renewal snapshot. Purchase settlement requires its
`SourcePaymentTransactionId`; renewal settlement requires a succeeded payment attached to one of that renewal's
attempts. Tenant, account, currency and exact amount must match. Source unique indexes retain one invoice per
obligation even after voiding, and the settlement index allows a payment to settle at most one invoice. Only exact
full settlement exists: no allocation or partial settlement.

## Receipts and recovery

`ReceiptIssuancePurpose` is closed: only `OriginalVerifiedPayment` (1), enforced by `Receipt.EnsureSupportedPurpose`,
`CK_Receipts_IssuancePurpose` and `UX_Receipts_Tenant_OriginalPayment` (one per payment). A receipt states a
verified external collection with a server-derived description. Wallet receipts additionally require a committed,
exact full wallet-credit record. Equivalent repeats
return the existing receipt, and different details raise `ReceiptIssuanceConflictException`. The settled invoice is
derived from the payment's purchase or renewal, never named by callers.

`IssueReceiptHandler` validates before opening the transaction, then allocates, settles, inserts and saves in one
transaction. It recovers only `ReceiptAlreadyIssuedException`, `InvoiceSettlementConflictException` and
`FinancialDocumentConcurrencyException`: roll back and dispose, `DiscardChanges()`, reload committed rows, then
return the equivalent winner or raise a domain conflict. Propagate everything else.

## Money and numbering

Amounts are `decimal(28,9)` actual currency amounts within ±`FinancialDocumentMoney.MaximumAmount`. Quantities are
`decimal(18,6)` within `MaximumQuantity`. Validate inputs and running totals before mutating; a failed `AddLine`
leaves the draft unchanged. Currency comes from reference data through `FinancialDocumentCurrency.FromReferenceData`
(`CurrencyPrecision`, `CurrencyDecimalPlaces` ≤ 4, column still named `CurrencyMinorUnitExponent`) and must match at creation and issuance. Rounding is
midpoint-to-even at the line boundary. Receipts carry `MonetaryRepresentationVersion = 1`. Tax is always an explicit
`TaxSnapshot`.

Drafts consume no number. Allocate with `IFinancialDocumentNumberAllocator` inside the caller's transaction, after
all validation and before unrelated changes are staged. A rollback releases the number.

## Immutability and timestamps

Two layers, both required:

- `FinancialDocumentImmutabilityInterceptor` validates Added, Modified and Deleted invoices, lines, tax and party
  snapshots, and receipts against the committed row, so detached updates are judged too. A committed row-version
  mismatch raises `FinancialDocumentConcurrencyException`.
- Migration `AddFinancialDocumentsDomain` installs `TR_FinancialDocuments_*` BEFORE row triggers and TRUNCATE guards
  (functions `financial_documents.enforce_*_integrity()`) that cover `ExecuteUpdate`, `ExecuteDelete` and raw SQL.
  They raise `integrity_constraint_violation`, which `FinancialDocumentConflictTranslationInterceptor` maps to
  `FinancialDocumentImmutabilityException`.

When changing invoice or receipt columns or rules, update the domain, interceptor, check constraints and trigger
SQL together. Persist invoices as drafts first, because issuance must be an UPDATE (the trigger re-checks line sums).
Normal due dates cannot precede issuance. A past due date is allowed only when the invoice is issued and settled in
the same transaction (`IssueInvoiceCommand.SettlementPaymentTransactionId`) by a verified payment of its own source
that completed no later than issuance; the aggregate and `TR_FinancialDocuments_WorkflowInvoices` both check it. Status timestamps never regress, `PaidAtUtc` is the payment's completion instant, and receipt `IssuedAtUtc` is not
earlier than `VerifiedPaymentAtUtc`. Superusers, `session_replication_role = replica` and disabled triggers are
outside the guarantees and are reserved for migrations, test cleanup and audited maintenance.

## Automatic workflow integration

There is no workflow service: each Consumer handler (`GenerateFinancialDocumentsForPayment`,
`IssueSubscriptionRenewalInvoice`, `VoidSubscriptionRenewalInvoice`) orchestrates its own steps with the Application
handlers, `VerifiedSettlementEvidenceLoader` and `FinancialDocumentIssuanceContextResolver`. Shared Consumer helpers
stay narrow: `InvoiceDraftIssuer` (draft creation/issuance with race recovery) and
`SubscriptionRenewalInvoiceIssuer` (renewal invoice rules). Handlers are triggered by outbox commands sent after the
payment, wallet credit or renewal change commits, so a document failure never rolls those back. Each step commits on
its own and every step first reloads committed state, so redelivery resumes an interrupted run (existing draft →
issue, issued → settle, missing receipt → issue).

`Application.ServiceCollectionExtensions.AddFinancialDocumentIssuance()` is the shared composition boundary for the
Application issuance handlers, verifiers and resolvers used by both WebAPI and Consumer. Consumer must register this
narrow set rather than the complete `AddApplication()` graph; its integration composition test resolves every
registered Consumer handler to catch missing constructor dependencies before message dispatch.

Failure policy (never log-and-acknowledge a failure):

- Permanent data/config failures throw `CannotProcessMessageNonTransientException` (dead-lettered at once, no inbox
  entry, replayable after remediation). Application stays broker-agnostic: the resolver throws
  `FinancialDocumentIssuanceException`; `Consumer/FinancialDocuments/FinancialDocumentMessageFailures` translates it,
  `InvoiceSettlementConflictException`, `FinancialDocumentImmutabilityException` and `AggregateStateException`.
  Covers: missing/foreign payment, renewal or subscription source; non-`Succeeded` payment or missing completion
  time; unsupported intent; missing purchase expiry or payer identity; wallet without stakeholder billing account or
  exact credit; no tax approval or invalid issuer; missing/invalid recipient;
  invoice paid by another payment or voided before its payment (manual reconciliation, no reopen/refund).
- Transient failures (concurrency, DB/broker) propagate and are requeued up to the delivery limit. Never use
  `FailedToProcessMessageException` for retries: the library drops it without retry.
- Documented no-ops (acknowledged): issuance disabled (an explicit tenant opt-out is never bypassed by the project
  fallback), before a tenant-specific activation boundary, underpaid wallet top-up, non-billable renewal or one without a
  deadline, renewal ended unpaid/extinguished, duplicates, and voids that are stale (not extinguished) or already
  Void/Paid.

Rules:

- Initial purchase: the invoice is issued and settled atomically with the payment's original `ExpiresAtUtc` as due
  date, then the receipt. Activation failure does not suppress it.
- Renewal: `CollectionDeadlineUtc` (fixed at creation) is the immutable due date. Issued when charging starts, never
  after collection ended unpaid, settled only by the succeeded attempt's payment. Void only when
  `IsObligationExtinguished`; the `TR_FinancialDocuments_RenewalInvoiceVoids` trigger (migration
  `AddFinancialDocumentReconciliationRequests`) also rejects voiding while an attempt is pending, processing,
  succeeded or awaiting reconciliation. Paid invoices are never voided.
- Migration `HardenFinancialDocumentWorkflows` serializes both sides on the authoritative renewal row. Its attempt
  trigger rejects pending/submitted/unknown inserts or reopen transitions after the renewal invoice is Void or the
  obligation is terminal. A Succeeded transition remains allowed after void so verified evidence for a request sent
  earlier is retained and routed to the existing manual-reconciliation/dead-letter path; it never reopens or settles
  the void invoice. Keep this lock order (renewal row, then invoice/attempt validation) and tenant scope.
- Wallet top-up: receipt only, after an exact `WalletFunding` credit into the payer's wallet has committed.
- Project fallback: tenants without a `TenantFinancialDocumentSettings` row always use the issuer configured in
  `FinancialDocuments:Issuance`; it has no enabled flag or activation boundary. A tenant settings row remains an
  all-or-nothing override and may explicitly disable issuance or set its own activation boundary. For that boundary,
  wallet and purchase use payment creation and every renewal document uses renewal creation (handlers and
  reconciliation alike).
- Receipts are immutable: an existing receipt is verified against evidence and kept, never rewritten after config or
  issuer changes. A receipt issued before its invoice keeps `RelatedInvoiceId` null.
- `FinancialDocumentIssuanceContextResolver` returns `Resolved`, `Disabled` or `BeforeActivationBoundary` and throws
  for anything else. `FinancialDocumentIssuanceOptions.Validate()` runs at Consumer and Jobs startup; both hosts must
  carry the same complete project issuer and explicit no-tax approval in `FinancialDocuments:Issuance`.
- `InvoiceIssued` / `ReceiptIssued` outbox events carry identifiers only and commit with the document.
- `ExternalBusinessOperation` invoices cannot leave Draft except to Void (verifier and trigger fail closed).

Reconciliation (`Jobs/FinancialDocuments`, `Jobs:FinancialDocuments:Reconciliation`; every value required, no code
defaults, validated at startup) re-sends the same commands for incomplete outcomes in the look-back window: missing
wallet receipts, purchase/renewal invoices missing, still Draft or unsettled by the payment, missing receipts, and
unvoided invoices of extinguished renewals. `financial_documents."ReconciliationRequests"` (unique per operation and
source) tracks `RequestCount`/`LastRequestedAtUtc` and the last command message id: skip while within `RecheckDelay`
or while that command remains undispatched in the outbox, and suppress after `MaxRequests` (warning). Filters apply
before the batch limit so failing operations cannot starve others; each
request has a fresh message id. Tenants using the project fallback are eligible throughout the look-back window;
tenant overrides retain their enabled flag and activation boundary. Reset a row (delete or `RequestCount = 0`) after manual remediation; operations older
than `LookBack` need DLQ replay or a temporarily widened window. It never creates documents and is not a backfill.

## Read API

Customer: `GET /api/v1/invoices[/{id}]`, `GET /api/v1/receipts[/{id}]` (`RequireActiveSession`). Admin:
`/api/v1/admin/invoices[/{id}]`, `/api/v1/admin/receipts[/{id}]` behind `financial-documents.read`. Invoice and receipt
all four controllers expose rate-limited `POST /{id}/export` commands requiring a UUID `Idempotency-Key`; WebAPI
returns `202` and never renders or uploads PDF bytes. Consumer generates from persisted document snapshots, never
current customer/plan state, through the shared asynchronous export lifecycle. Thin controllers,
FluentValidation, `IFinancialDocumentReadModelRepository` over `AppReadDbContext` (no tracking).

- Access: `FinancialDocumentAccessScope.ForCustomer(tenant, stakeholder, ownerType?)` is built from `ActorContext`
  only, and `CustomerBillingAccountAccess.Accessible` applies it **in the query**: account tenant = actor tenant, the
  stakeholder must persist in that tenant. Customer financial-document and subscription controllers carry
  `RequireTenantMembership`; middleware validates the authenticated user's stakeholder tenant against `X-Tenant-Id`
  before action execution, and the query still enforces the same relationship. Never trust the header alone. The
  account is tenant-owned or the stakeholder's own. An inaccessible document returns the same 404
  (`invoice_not_found` / `receipt_not_found`) as a missing one. Customers never see drafts; admins see drafts only with
  `status=Draft`. Admin scope is cross-tenant; `tenantId` only narrows.
- Paging: keyset cursor/limit (≤100), no total count, ordering by the sort key then `Id` in the same direction
  (unique tie-breaker); null keys (`DueAt`/`PaidAt`, draft `Number`) sort last ascending and first descending, as in
  PostgreSQL. `FinancialDocumentCursor` binds the cursor to its document type, sort field and direction (mismatch →
  400) and round-trips keys exactly; `FinancialDocumentKeyset` builds the strictly-after predicate. Ids are paged first, then rows and related data are loaded in batched
  lookups (no N+1). Date ranges are half-open `[from, to)`. Search uses escaped `ILIKE`.
- Status: `InvoiceDisplayStatusRules` is the single definition; `Overdue` is derived from `DueAtUtc < now`
  (`TimeProvider`) for `Issued` invoices, never persisted by reads, and SQL filters mirror it. Paid, Void and Draft are
  never overdue. Each Consumer generation attempt captures one UTC evaluation instant and passes it to the renderer,
  which uses the same rule; rendering is presentation-only and never changes invoice state or dates. Draft invoices
  are not authoritative PDF exports.
- Payment eligibility is separate from display status: `InvoicePaymentAvailabilityRules` returns a reason code and
  `isPayable` is always false. Customer-initiated invoice payment is deliberately unavailable: purchase invoices are
  issued only after their payment succeeded, and renewal invoices are settled only by a merchant-initiated attempt
  payment (recurring authorization + retry policy). Any new pay flow must keep that reconcilable, not weaken settlement.
- Customer payment info is provider name, method type, merchant reference and completion time; `ProviderReference`
  and payment ids are admin-only. Never project provider payloads or instrument data.
- Billing history, purchase status and wallet top-up detail carry nullable `invoiceId/Number` and
  `receiptId/Number` from issued documents only (`PaymentFinancialDocumentReferences`, batched per page). Wallet
  top-ups never reference an invoice.

There is no automatic Overdue transition or overdue notification. There is no customer pay endpoint, partial
settlement, refund, chargeback or credit-note processing. Admin invoice summary totals are grouped by currency and
must never be combined across currencies. Summary/list date inputs are normalized to UTC and retain half-open
`[IssuedFromUtc, IssuedToUtc)` semantics; their FluentValidation currency and date-range rules stay aligned.
The obsolete synchronous PDF and document-notification resend endpoints do not exist. `ExportReady` goes to the
authenticated requester's current verified email, not the document's historical recipient; that historical party
remains part of the immutable PDF content.

Purchase documents read plan code and name from the purchase snapshot. Renewal documents read those fields from
the renewal snapshot copied from the paid term. When a legacy paid term lacks a name, a new renewal can capture the
name of the matching plan at creation. The migration can recover a legacy renewal code from the period ending at
its boundary. Already-created documents retain a null name where no historical name was recorded.

PDFs use persisted parties, line items and verified settlement references. The layout identifies void invoices,
separates the original total from paid and outstanding amounts, and formats amounts using the saved currency
precision. Money-summary panels measure the actual embedded-font widths, widen within page margins, keep a minimum
label/value gap and stack a row only when its exact amount cannot share the line; calculated panel height participates
in pagination. The renderer embeds the SIL OFL Noto Sans regular and bold faces and uses the WebAPI's
SkiaSharp no-dependencies native package on Linux. The base face covers Latin (including accents), Greek and
Cyrillic. Complex script shaping and CJK fallback are outside this layout's supported coverage.
