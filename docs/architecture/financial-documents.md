# ADR: Financial document domain

**Status:** Accepted for BE-DOC-01 foundation; policy approvals listed below remain release gates.

## Decision

Invoices and receipts are separate aggregates in the `FinancialDocuments` bounded area. An invoice is an independently persisted request for payment with a Draft → Issued → Paid/Overdue/Void lifecycle. A receipt is immutable evidence of a verified, attributable payment. Neither is a view over a payment, subscription, plan, stakeholder, or tenant record.

Both documents retain immutable issuer, recipient, currency, amount, source, and version snapshots. Current owner or plan changes therefore cannot rewrite historical evidence. The existing tenant-scoped `BillingAccount` remains the commercial owner; no second ownership model is introduced. Composite foreign keys enforce invoice/receipt and BillingAccount tenant consistency. Optional payment, purchase, and related-invoice links use tenant-scoped keys where those entities carry a tenant.

Payment state, subscription fulfillment, and document state are intentionally independent. Only a persisted `PaymentTransaction` in `Succeeded` state with a completion instant can become `VerifiedSettlementEvidence`. A raw webhook, redirect, client status string, pending/failed payment, or subscription fulfillment cannot issue a receipt or settle an invoice. BE-DOC-01 supports exact full invoice settlement only. Underpaid wallet credits are deliberately not wired to receipt issuance; a later approved flow may receipt the verified collected amount, never the requested amount.

Invoice source attribution and settlement attribution use separate references. `PaymentTransactionId` is populated only when the payment is the invoice's declared source; `SettlementPaymentTransactionId` records the verified payment that later satisfies any eligible invoice. This preserves the original source shape when a subscription or external operation is paid.

## Money, tax, and rounding

Persisted document amounts are decimal major-unit values (`decimal(28,9)`). The currency code and minor-unit exponent are snapshotted, and monetary representation version `1` means decimal major units rounded to that exponent. The payment domain continues to store whole minor units; `VerifiedSettlementEvidence.FromSucceededPayment` is the explicit boundary that validates whole minor units and divides by the currency's power of ten. Unsupported exponents are rejected.

Quantity is decimal with at most six fractional digits. Quantity × unit price and percentage-tax calculations use `decimal`, then round at the line boundary to the snapshotted currency exponent with midpoint-to-even rounding. Discounts use major units and cannot exceed the rounded line subtotal. Zero-priced lines are allowed for included items, but an invoice still requires a positive grand total before issuance. All accumulation is checked and overflow fails the operation.

Tax is never inferred. Every line requires an explicit `TaxSnapshot`: either `ExplicitNoTax` with a zero percentage, or a trusted explicitly supplied decimal percentage from 0 through 100 (up to four decimal places). Missing tax policy is invalid. Product/legal approval is required before any non-zero production tax policy is enabled.

## Numbering and transactions

Draft invoices consume no number. The infrastructure-owned sequence row has the natural key `(TenantId, DocumentType, Series)` in PostgreSQL. Allocation uses EF Core optimistic concurrency inside the caller's active transaction, with an explicit savepoint per attempt and a bounded retry for concurrent row creation or update. Allocation must happen before unrelated changes are staged so retry rollback cannot discard caller work. Invoice and receipt series are separate; database unique indexes protect tenant/public-number and tenant/series/numeric-sequence combinations.

The default series is the four-digit UTC year of issuance. Numbers are `INV-{series}-{sequence:D6}` and `RCT-{series}-{sequence:D6}`. Allocation and document persistence commit together. A rollback also rolls back the sequence update, so gaps are not deliberately consumed; operational gaps may still be accepted if future database or legal policy changes require them. Issued numbers are immutable and voided invoices retain their identities.

## Lifecycle and immutability

Draft invoice parties and lines may be edited only through aggregate methods. Issuance requires both party snapshots, at least one positive line, a valid currency snapshot, and a due date not earlier than issuance. Issued/overdue invoices reject financial and party edits. Overdue transition is explicit, UTC-based, idempotent only after it has occurred, and does not require a new scheduler. Paid requires exact tenant, currency, and amount reconciliation against trusted evidence. Paid invoices cannot be voided; refunds, reversals, and credit notes are future separate records and never rewrite the original invoice or receipt.

Receipts are created fully issued and expose no mutation methods. A receipt has one scalar description; a separate one-row line collection would add no information and is intentionally absent. Source-purpose uniqueness `(TenantId, SourceType, SourceIdentity, IssuancePurpose)` prevents webhook replay or retry from producing duplicate receipts while leaving room for a future approved purpose to document a distinct event from one source. Concurrent issuers recover from the unique conflict by rolling back, clearing rejected tracked state, and reloading the winner; the retry is idempotent only when all immutable receipt details match.

Receipt issuance proves that the payment belongs to the selected BillingAccount, not merely the same tenant. Wallet funding requires the payment stakeholder to match a stakeholder-owned BillingAccount. Subscription payments require the persisted `SubscriptionPurchase` to match the payment, tenant, currency, initiating stakeholder, and BillingAccount. Related invoices must match both BillingAccount and currency.

Generic audit interceptors stamp all aggregate and line records. The financial-document SaveChanges interceptor rejects changes to issued invoice roots, owned party/tax snapshots, lines (including when the parent is not tracked), receipt roots, and soft-delete conversions. Financial documents do not permit routine domain deletion. Foreign keys use `Restrict` so deletion of current related data cannot cascade into issued evidence. Mutable invoice rows use PostgreSQL optimistic concurrency. `ExecuteUpdate`, `ExecuteDelete`, and direct SQL bypass SaveChanges interception and are therefore limited to explicitly reviewed migrations, test cleanup, and administrative maintenance.

## Migration and rollback

`AddFinancialDocumentsDomain` is additive: it creates a new schema/tables/indexes and tenant-scoped alternate keys on existing payment and subscription-purchase tables. The previous application version ignores the added objects and remains compatible after migration. Production rollback restores the previous application image and leaves the additive schema in place. A later reviewed migration may remove the schema only after confirming no documents exist and no deployed version uses it; the deployment pipeline must not assume a transaction spans the full migration run.

## Privacy and retention

Snapshots contain only document-relevant party data. Callers should omit optional contact/address/tax fields that are not required for the approved document policy. Read contracts must be owner/admin scoped and must not expose provider payloads, raw webhooks, or internal exceptions. Retention and erasure rules for legally retained documents require product/legal approval; routine soft deletion must not erase issued evidence.

## Planned API contract (not exposed by BE-DOC-01)

Future owner reads are expected at `GET /api/v1/invoices`, `GET /api/v1/invoices/{id}`, `GET /api/v1/receipts`, and `GET /api/v1/receipts/{id}`. Administrative reads/actions are expected under `/api/v1/admin/invoices` and `/api/v1/admin/receipts`, with explicit issue, void, and receipt-source lookup actions. PDF download and email/resend are later capabilities. No unsupported route is added to OpenAPI in this change.

Responses should include internal id, public number, document type/status, version, currency code, `amountUnit: "major"`, currency exponent, decimal amounts, UTC dates, minimized issuer/recipient snapshots, invoice lines (or the receipt's scalar description), and safe typed source references. They must use the existing RFC 9457 error contract and stable codes. Example issued invoice summary:

```json
{
  "id": "019b0c6e-6710-7d4a-9000-000000000001",
  "publicNumber": "INV-2026-000001",
  "documentType": "Invoice",
  "status": "Issued",
  "documentVersion": 1,
  "currencyCode": "NGN",
  "currencyMinorUnitExponent": 2,
  "amountUnit": "major",
  "grandTotal": 1250.00,
  "issuedAtUtc": "2026-12-10T12:00:00Z",
  "dueAtUtc": "2026-12-17T12:00:00Z",
  "source": { "type": "SubscriptionPurchase", "id": "019b0c6e-6710-7d4a-9000-000000000002" }
}
```

Action requests must never accept a payment status as truth. Settlement/receipt actions identify persisted evidence for the server to re-read. Conflict, tenant mismatch, invalid transition, money mismatch, and concurrency failures need distinct stable error codes before public endpoints ship.

## Deferred integration

BE-DOC-01 does not auto-create documents, backfill history, render/store PDFs, send email, expose endpoints, calculate jurisdictional tax, support partial invoice payment, issue credit notes, or implement refunds. Billing history remains payment/subscription history. Future PDF, email, reporting, and administrative workflows consume the immutable stored snapshots.

## Release approval requirements

- Jurisdiction-specific invoice/receipt fields, numbering rules, retention, and void/correction rules.
- Production issuer identity and required recipient PII.
- Approved zero/non-zero tax policies and rounding disclosure.
- Whether rollback-reused sequence values or mandatory gap preservation is legally required.
- Receipt eligibility for underpaid wallet funding, refunds, reversals, chargebacks, and multiple issuance purposes.
- Authorization scopes and privacy redaction for owner and administrative reads.
