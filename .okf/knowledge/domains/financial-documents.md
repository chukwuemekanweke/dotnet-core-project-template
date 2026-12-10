---
type: domain
title: Financial Documents Domain
description: Persistent invoice and receipt aggregates, immutable snapshots, trusted settlement, decimal document money, and transactional tenant-scoped numbering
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
    - src/BackendProjectTemplate.Application/FinancialDocuments/**
    - src/BackendProjectTemplate.Infrastructure/Persistence/FinancialDocumentNumberAllocator.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Interceptors/FinancialDocumentImmutabilityInterceptor.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/FinancialDocument*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Invoice*.cs
    - src/BackendProjectTemplate.Infrastructure/Persistence/Configurations/Receipt*.cs
    - src/BackendProjectTemplate.Infrastructure/Migrations/*_AddFinancialDocumentsDomain.cs
    - tests/unit/BackendProjectTemplate.Domain.UnitTests/FinancialDocuments/**
    - tests/unit/BackendProjectTemplate.Application.UnitTests/FinancialDocuments/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/FinancialDocuments/**
governance: constraint
---
## Boundary and evidence

`Invoice` and `Receipt` are separate aggregates. An invoice is a persisted request for payment with
Draft, Issued, Paid, Overdue and Void states; a receipt is immutable evidence of verified attributable
payment. Neither is reconstructed from current payment, subscription, tenant, stakeholder or plan data.
Both preserve issuer, recipient, currency, source and amount snapshots and retain the existing tenant-scoped
`BillingAccount` as commercial owner.

Only `VerifiedSettlementEvidence.FromSucceededPayment` may bridge a persisted, completed
`PaymentTransaction` into invoice settlement or receipt issuance. Never accept a client status, raw webhook,
redirect, subscription fulfillment, pending/failed payment or free-form payment reference as settlement truth.
BE-DOC-01 supports exact full invoice settlement and succeeded payment receipts only. Underpaid wallet-funding
receipts, refunds, reversals and credit notes remain deferred and must never rewrite the original document.

## Money, tax and lifecycle

Document money is persisted as `decimal(28,9)` major-unit values with snapshotted currency code/exponent and
representation version. The payment domain remains whole minor units: `VerifiedSettlementEvidence` is the
explicit conversion boundary and rejects fractional minor units or unsupported exponents. Quantity has at most
six decimal places. Quantity multiplication and decimal percentage tax round at the line boundary to the
currency exponent with midpoint-to-even; discounts and aggregate sums use checked arithmetic. Zero-priced lines
are valid, but the invoice total must be positive at issuance. Every line requires an explicit tax snapshot.
Missing tax is invalid; `ExplicitNoTax` is a deliberate policy, not a fallback.

Draft invoices alone may change parties or lines. Issuance requires complete parties, at least one positive line,
valid due-date ordering and an allocated number. Issued snapshots are immutable. Overdue transition is explicit
and UTC-based. Paid requires tenant, currency and exact amount reconciliation. Paid invoices cannot be voided;
void retains identity, reason, actor and timestamp. Financial documents are not routinely soft-deleted and all
foreign-key deletes are restricted.

Invoice origin references and settlement evidence are distinct: `PaymentTransactionId` identifies a payment
source only when `SourceType` requires it, while `SettlementPaymentTransactionId` records the verified payment
that satisfied an issued invoice. Database checks require Paid invoices to have settlement evidence and prevent
that evidence from changing the declared source shape.

## Numbering and persistence

Public sequence persistence is infrastructure-owned and keyed naturally by `(TenantId, DocumentType, Series)`.
Allocation uses EF Core optimistic concurrency with per-attempt savepoints and bounded retry inside the caller's
active transaction; it must run before unrelated changes are staged. Number allocation and document persistence
must commit together.
Draft invoices consume no number. Invoice and receipt sequences are independent, and unique indexes protect
tenant/public-number, tenant/series/numeric-sequence, and receipt source/purpose identities. Default series is
the UTC issuance year; formatting is `INV-{series}-{sequence:D6}` or `RCT-{series}-{sequence:D6}`.

Application issuance handlers use repositories, `IUnitOfWork`, and `IFinancialDocumentNumberAllocator`; they
never access EF directly. Receipt issuance re-reads BillingAccount, payment and currency and proves attribution:
wallet funding must match a stakeholder-owned account, while subscription payments must match their persisted
purchase and BillingAccount. A related invoice must match the account and currency and is settled in the same
transaction. Concurrent receipt uniqueness conflicts reload the winner and succeed only when its immutable
details are equivalent. A receipt stores one scalar description rather than a redundant line collection.

The SaveChanges interceptor rejects issued-root, party, line and tax-snapshot mutation (including soft-delete
conversion and an untracked line whose parent is already issued). `ExecuteUpdate`, `ExecuteDelete`, and direct SQL
bypass SaveChanges interceptors, so they are restricted to reviewed migration, cleanup, or administrative code.
No public HTTP endpoints, automatic payment-event wiring, PDF, email or historical backfill exists in BE-DOC-01.
