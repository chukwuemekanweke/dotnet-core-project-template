---
type: domain
title: Financial Documents Domain
description: Invoice and receipt aggregates - verified source chains, settlement only by the source payment, automatic outbox-driven issuance for subscriptions and wallet funding, one original receipt per payment, decimal document money limits, EF and PostgreSQL-trigger immutability, transactional numbering and conflict recovery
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
    at: "2026-12-10T00:00:00Z"
    by: agent
status: stable
code_refs:
    - src/BackendProjectTemplate.Domain/FinancialDocuments/**
    - src/BackendProjectTemplate.Domain/Payments/Specifications/BillingAccountByTenantAndIdSpecification.cs
    - src/BackendProjectTemplate.Domain/Payments/Specifications/PaymentTransactionByTenantAndIdSpecification.cs
    - src/BackendProjectTemplate.Domain/Subscriptions/Specifications/SubscriptionPurchaseByTenant*.cs
    - src/BackendProjectTemplate.Domain/Subscriptions/Specifications/SubscriptionRenewal*.cs
    - src/BackendProjectTemplate.Application/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/FinancialDocumentNumberAllocator.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Interceptors/FinancialDocument*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/FinancialDocument*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Invoice*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Receipt*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/PaymentTransactionConfiguration.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/SubscriptionPurchaseConfiguration.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_AddFinancialDocumentsDomain.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_IntegrateFinancialDocumentWorkflows.cs
    - src/BackendProjectTemplate.Consumer/FinancialDocuments/**
    - src/BackendProjectTemplate.Jobs/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/FinancialDocumentReconciliationReadModelRepository.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/TenantFinancialDocumentSettingsConfiguration.cs
    - src/BackendProjectTemplate.Domain/Subscriptions/Entities/SubscriptionRenewal.cs
    - tests/unit/BackendProjectTemplate.Domain.UnitTests/FinancialDocuments/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/FinancialDocuments/**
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

Amounts are `decimal(28,9)` major units within ±`FinancialDocumentMoney.MaximumAmount`. Quantities are
`decimal(18,6)` within `MaximumQuantity`. Validate inputs and running totals before mutating; a failed `AddLine`
leaves the draft unchanged. Currency comes from reference data through `FinancialDocumentCurrency.FromReferenceData`
(ISO table in `CurrencyMinorUnits`, exponent ≤ 4) and must match at creation and issuance. Rounding is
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

All automatic documents go through `Application/FinancialDocuments/Workflows/FinancialDocumentWorkflowService`, which
takes identifiers only, reloads committed records and is idempotent. Consumer handlers
(`GenerateFinancialDocumentsForPayment`, `IssueSubscriptionRenewalInvoice`, `VoidSubscriptionRenewalInvoice`) are
triggered by outbox commands sent after the payment, wallet credit or renewal change commits, so a document failure
never rolls those back. Each document step commits on its own.

- Initial purchase: only a `Succeeded` payment; the invoice is created, issued and settled atomically with the
  payment's original `ExpiresAtUtc` as due date, then the receipt is issued. Activation failure does not suppress it.
- Renewal: `SubscriptionRenewal.CollectionDeadlineUtc` (target period start + grace, fixed at creation) is the
  immutable due date. The invoice is issued when charging starts, never after collection ended unpaid, and settled
  by the succeeded attempt's payment. Void only when `IsObligationExtinguished` (Exhausted/Cancelled, no succeeded or
  unresolved attempt); paid invoices are never voided. A payment that surfaces after a void is logged as an error and
  not documented (no reopen, duplicate or refund). Renewals without a persisted deadline get no invoice.
- Wallet top-up: receipt only, after an exact `WalletFunding` credit into the payer's wallet has committed (the
  workflow receipt trigger re-checks it). Never an invoice. `Underpaid` payments get nothing.
- `SettleInvoiceHandler` settles an already-issued invoice independently of receipts, so invoice-after-receipt and
  receipt-after-invoice orders both converge. An existing original receipt is never regenerated on replay.
- `InvoiceIssued` / `ReceiptIssued` outbox events carry identifiers only and commit with the document.
- `FinancialDocumentIssuanceContextResolver`: a tenant settings row (`financial_documents."TenantSettings"`) wins,
  including an explicit disable; otherwise the disabled-by-default `FinancialDocuments:Issuance` project fallback.
  Both need an activation instant, a valid issuer and `ExplicitNoTaxApproved`. Operations created before the
  instant are historical and never documented (no backfill). Missing or invalid config defers and logs, without PII.
- `Jobs/FinancialDocuments` reconciliation (`Jobs:FinancialDocuments:Reconciliation`) re-sends the commands for
  eligible payments and renewals missing documents (bounded look-back, settle delay, batch size) so deferred or lost
  requests recover once configuration is fixed.
- `ExternalBusinessOperation` invoices cannot leave Draft except to Void (verifier and trigger fail closed).

There is no automatic Overdue transition or overdue notification. No public endpoints, PDF, email, partial
settlement, refund, chargeback or credit-note processing exists.
