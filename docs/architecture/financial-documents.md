# ADR: Financial document domain

**Status:** Accepted for the BE-DOC-01 foundation and BE-DOC-02 workflow integration. Public document APIs, rendering and notification delivery remain deferred.

## Decision

Invoices and receipts are separate aggregates in the `FinancialDocuments` bounded area. An invoice is an independently persisted request for payment with a Draft → Issued → Paid/Overdue/Void lifecycle. A receipt is immutable evidence that an external payment was verifiably collected. Neither is a view over a payment, subscription, plan, stakeholder, or tenant record.

Both documents keep immutable issuer, recipient, currency, amount, source, and version snapshots, so later owner or plan changes cannot rewrite historical evidence. The tenant-scoped `BillingAccount` remains the commercial owner; no second ownership model is introduced.

Payment state, subscription fulfillment, and document state stay independent. Only a persisted `PaymentTransaction` in `Succeeded` state with a server-recorded completion instant can become `VerifiedSettlementEvidence`. A raw webhook, redirect, client status, pending/failed payment, or subscription fulfillment cannot issue a receipt or settle an invoice.

## Invoice sources

An invoice declares exactly one source, and `InvoiceSourceVerifier` (Application) re-proves the whole chain from persisted, tenant-scoped records through repository specifications before a draft is created and again before a number is allocated:

| Source type | Value | Proven relationships |
|---|---|---|
| `SubscriptionPurchase` | 1 | Purchase exists in the tenant; same `BillingAccount`; currency id, ISO code and exponent from reference data match the purchase's expected currency; the purchase's own payment is the invoice's `SourcePaymentTransactionId` (same tenant, intent `Subscription`, same currency and amount). At issuance the invoice grand total must equal the purchase's agreed (tax-inclusive) price. |
| `ExternalBusinessOperation` | 4 | Retained as a schema value but rejected by source verification and the workflow integrity trigger until a trusted commercial source exists. |
| `SubscriptionRenewal` | 5 | Renewal, subscription, tenant, `BillingAccount`, target period, snapshotted price and currency are persisted before collection. Settlement must use a succeeded payment belonging to one of the renewal's attempts. |

`PaymentTransaction` (2) is used only as a receipt source. `WalletFunding` (3) remains retired: wallet funding never creates an invoice.

Composite foreign keys make these relationships hold in the database too:

- `(TenantId, BillingAccountId, BillingAccountOwnerType)` → `BillingAccounts`.
- `(TenantId, BillingAccountId, SubscriptionPurchaseId, CurrencyId, SourcePaymentTransactionId)` → alternate key `AK_SubscriptionPurchases_InvoiceSource`.
- `(TenantId, SourcePaymentTransactionId, CurrencyId)` and `(TenantId, SettlementPaymentTransactionId, CurrencyId)` → `AK_PaymentTransactions_TenantId_Id_CurrencyId`.
- Receipts reference payments by `(TenantId, PaymentTransactionId, CurrencyId)` and related invoices by `(TenantId, BillingAccountId, RelatedInvoiceId, CurrencyId)`.

## Settlement

A purchase invoice can be settled only by its declared source payment. A renewal invoice can be settled only by a succeeded payment attached to one of that renewal's attempts. Both require the same tenant, `BillingAccount`, currency and exact amount. `UX_Invoices_Tenant_SettlementPayment`, the per-purchase unique index and the per-renewal unique index enforce one settlement and one invoice per obligation, including after voiding. Only exact full settlement is supported.

The invoice to settle is always derived server-side from the payment's purchase or renewal; callers cannot name one. Settlement happens in three places, all idempotent: atomically with issuance when the obligation is already paid (`IssueInvoiceCommand.SettlementPaymentTransactionId`), inside receipt issuance, and through the independent `SettleInvoiceHandler`. The last one lets an invoice issued after its payment's receipt be settled without touching or reissuing that receipt, so invoice-before-receipt and receipt-before-invoice orders both converge.

## Receipts

A receipt records a verified external collection. Wallet funding receipts additionally require a committed, exact full wallet-credit transaction; successful payment alone is insufficient. Subscription receipts match either the persisted initial purchase or a persisted renewal attempt. Underpaid payments, failed attempts, refunds, reversals and chargebacks are excluded.

`ReceiptIssuancePurpose` is a closed policy with a single value, `OriginalVerifiedPayment` (1). Unknown purposes are rejected by the domain, the handler, and `CK_Receipts_IssuancePurpose`. `UX_Receipts_Tenant_OriginalPayment` allows one original receipt per payment. An equivalent repeat request returns the existing receipt. A request whose issuer, recipient or related invoice differs fails with `ReceiptIssuanceConflictException`.

### Concurrent issuance

The handler validates evidence and settleability before opening a transaction, then allocates the number, settles, inserts the receipt and saves in one transaction. Only these recognized conflicts are recovered: the original-receipt unique violation, the settlement unique violation, and invoice row-version conflicts (including a stale-state conflict the immutability guard detects when the committed row moved on). On any failure the handler rolls back and disposes the transaction, then discards tracked state and reloads committed data. It returns the winner if equivalent, raises `InvoiceSettlementConflictException` if another payment won, or raises `ReceiptIssuanceConflictException`. Unexpected failures propagate. A losing attempt leaves no receipt, settlement or consumed number.

## Money, tax, and rounding

Document amounts are decimal major units persisted as `decimal(28,9)`. The supported range is ±`9,999,999,999,999,999,999.999999999` with at most `min(exponent, 9)` fractional digits. Quantities are `decimal(18,6)` up to `999,999,999,999.999999`. Inputs, line results and running totals are validated against these limits before mutation. A line that would overflow throws and leaves the draft unchanged. Rounding is midpoint-to-even at the line boundary.

Currency id, ISO code and exponent come from reference data via `FinancialDocumentCurrency.FromReferenceData`, which uses the authoritative ISO 4217 table (`CurrencyMinorUnits`) and rejects unknown codes or exponents above 4. They are checked when a draft is created and again at issuance. Payments remain whole minor units. Settlement evidence carries the resolved currency and converts by `10^exponent`, rejecting fractional minor units. Receipts store `MonetaryRepresentationVersion = 1` (decimal major units rounded to the snapshotted exponent) so a later representation can coexist.

Tax is never inferred. Every line requires an explicit `TaxSnapshot` (`ExplicitNoTax`, or a trusted percentage from 0 to 100 with up to four decimal places). Non-zero production tax policy needs product/legal approval.

## Numbering and transactions

Drafts consume no number. The sequence row `(TenantId, DocumentType, Series)` is allocated with optimistic concurrency and per-attempt savepoints inside the caller's transaction. Allocation must happen before unrelated changes are staged, and only after every source, currency, party, amount and settleability check has passed. Allocation and document persistence commit together, so a rollback also releases the number. The default series is the UTC issuance year: `INV-{series}-{sequence:D6}` and `RCT-{series}-{sequence:D6}`.

## Lifecycle, timestamps, and immutability

Drafts change only through aggregate methods. Normal issuance requires `DueAtUtc ≥ IssuedAtUtc`. The only exception is retrospective issuance of an already-paid initial-purchase or renewal invoice, described below. Timestamps cannot regress. Renewal due dates are immutable. `PaidAtUtc` is the payment's verified completion instant and cannot be later than the recording instant. Receipts require `IssuedAtUtc ≥ VerifiedPaymentAtUtc`. Paid invoices cannot be voided. Refunds, reversals and credit notes remain separate future records.

Immutability has two layers:

1. **EF (`FinancialDocumentImmutabilityInterceptor`)** compares every Added, Modified and Deleted invoice, line, tax snapshot, owned party snapshot and receipt with the *committed* row, loaded without tracking. It does not trust tracked original values, so detached or forged updates are judged against the database. It rejects non-draft inserts, identity changes, any issued-content change (including owned snapshot replacement), invalid transition metadata, deletes or soft deletes of non-drafts, and any receipt modification or deletion. If the committed row's version differs from the entity's original version, it raises `FinancialDocumentConcurrencyException` instead, so stale writers can reload.
2. **PostgreSQL (migration `20261210173159_AddFinancialDocumentsDomain`)** adds `BEFORE INSERT/UPDATE/DELETE` row triggers (`TR_FinancialDocuments_Invoices`, `_InvoiceLines`, `_Receipts`) backed by the `financial_documents.enforce_*_integrity()` functions, plus `TRUNCATE` guards. They cover the paths EF cannot see (`ExecuteUpdate`, `ExecuteDelete`, raw SQL): invoices are inserted only as drafts and deleted only as drafts; identity, issued content and parties are immutable; transitions follow the state machine with non-regressing timestamps; issuance requires line sums equal to totals; Paid re-validates the payment. Lines can change only while the parent is a draft (the parent row is locked `FOR SHARE`, so a concurrent issuance waits and then fails on the changed row). Receipts are insert-only and must match a succeeded payment. Violations raise `integrity_constraint_violation` with constraint `TR_FinancialDocuments_*`, which the conflict translator maps to `FinancialDocumentImmutabilityException`.

Privileged database operations are deliberately outside these safeguards: superusers, `session_replication_role = replica`, and disabling or dropping triggers. They are reserved for reviewed migrations, test cleanup, and audited break-glass maintenance.

## Migration and rollback

BE-DOC-02 uses the additive `IntegrateFinancialDocumentWorkflows` migration and does not rewrite the merged BE-DOC-01 migration. It adds the nullable `SubscriptionRenewals.CollectionDeadlineUtc` column, renewal attribution on invoices, the `financial_documents."TenantSettings"` table, uniqueness and foreign keys, revised checks, and two triggers: `TR_FinancialDocuments_WorkflowInvoices` (renewal attribution is immutable, external-operation invoices cannot leave Draft except to Void, a past due date needs a succeeded source payment completed before issuance, renewal settlement must use one of the renewal's attempts) and `TR_FinancialDocuments_WorkflowReceipts` (wallet receipts need an exact funding credit into the payer's wallet). Its `Down` drops the triggers and functions first.

Existing renewals keep a null deadline and never receive an automatic invoice. The per-purchase unique index no longer excludes voided invoices, so the migration fails if BE-DOC-01 data already holds a voided and a live invoice for the same purchase; check for that before deploying. Rollback restores the previous application image and leaves the additive schema in place.

## Party snapshots and privacy

Future endpoints must build issuer and recipient snapshots from authoritative records (tenant issuer profile, `BillingAccount` owner), never from client-supplied names, addresses or tax identifiers. Include only document-relevant fields. Read contracts must be owner/admin scoped and must not expose provider payloads or internal exceptions. Retention and erasure rules need legal approval; routine soft deletion never erases issued evidence.

## Planned API contract (not exposed by BE-DOC-01)

Owner reads are expected at `GET /api/v1/invoices`, `GET /api/v1/invoices/{id}`, `GET /api/v1/receipts`, and `GET /api/v1/receipts/{id}`, and administrative routes under `/api/v1/admin/invoices` and `/api/v1/admin/receipts`. Responses should include id, public number, type/status, version, currency code, `amountUnit: "major"`, exponent, decimal amounts, UTC dates, minimized snapshots, lines (or the receipt description) and safe typed source references, using the RFC 9457 error contract with distinct stable codes for conflict, tenant mismatch, invalid transition, money mismatch and concurrency. Action requests never accept a payment status as truth.

## BE-DOC-02 automatic workflow integration

`FinancialDocumentWorkflowService` (Application) owns every automatic document. Consumer handlers call it for three outbox commands, each sent only after the business change commits:

| Command | Sent by | Effect |
|---|---|---|
| `GenerateFinancialDocumentsForPaymentCommand` | Successful subscription payment confirmation; wallet credit after it commits | Initial purchase: create, issue and settle the invoice atomically, then the receipt. Renewal payment: issue or settle the renewal invoice, then the receipt. Wallet top-up: receipt only. |
| `IssueSubscriptionRenewalInvoiceCommand` | Renewal creation | Issue the renewal invoice while collection is open. |
| `VoidSubscriptionRenewalInvoiceCommand` | Exhaustion, cancellation, expiry | Void the unpaid renewal invoice once the obligation is extinguished. |

Each document step commits on its own. A failure never rolls back the payment, wallet credit, activation or renewal, and redelivery picks up where the previous attempt stopped. Source unique indexes and the receipt-per-payment index make concurrent workers converge on one invoice and one receipt; numbers are only allocated inside the transaction that issues.

**Initial purchases.** Only a `Succeeded` payment is documented; pending, failed, expired and underpaid payments get nothing. The invoice states the plan bought, not that the subscription was activated, and activation failure does not suppress it. `DueAtUtc` is the payment's original `ExpiresAtUtc`. When processing happens after that deadline, the invoice is issued with the original due date and settled in the same transaction; `IssuedAtUtc` is never backdated. The aggregate and the workflow trigger both require the settling payment to belong to the invoice's own source and to have completed no later than issuance.

**Renewals.** `SubscriptionRenewal.CollectionDeadlineUtc` (target period start plus the grace period, persisted when the renewal is created) is the invoice due date and never changes with later configuration. It is also when collection stops: a retry past it exhausts the renewal and expiry is scheduled at it. The invoice is issued when charging begins and needs no saved authorization. Multiple attempts produce one invoice; only the succeeded attempt's payment settles it and gets a receipt. If a payment surfaces before the invoice, the invoice is issued and settled atomically. No invoice is started once collection has ended unpaid. A renewal invoice is voided only when the renewal is Exhausted or Cancelled with no succeeded and no unresolved attempt; a paid invoice is never voided. A payment that succeeds after its invoice was voided is logged as an error for manual reconciliation: no reopening, second invoice, receipt or refund.

**Wallet funding.** Never invoiced. A receipt is issued only after a `WalletFunding` credit for the exact payment amount and currency has committed into a wallet owned by the paying stakeholder in the same tenant; successful payment alone is not enough.

**Configuration.** `FinancialDocumentIssuanceContextResolver` uses a tenant's `TenantSettings` row when one exists, including an explicit disable, which is never bypassed by the project fallback. Without a row it uses the `FinancialDocuments:Issuance` project section, which is disabled in checked-in configuration and contains no invented legal identity. Both require an enabled flag, `AutomaticIssuanceStartsAtUtc`, a valid issuer (two-letter country code) and `ExplicitNoTaxApproved`; the issuer and tax policy always come from one profile. Operations created before the activation instant are historical and are never documented automatically. Missing or invalid configuration defers issuance and logs without addresses, tax ids or payloads.

```json
"FinancialDocuments": {
  "Issuance": {
    "Enabled": false,
    "AutomaticIssuanceStartsAtUtc": "2027-01-01T00:00:00Z",
    "IssuerName": "<approved legal name>",
    "IssuerCountryCode": "NG",
    "ExplicitNoTaxApproved": false
  }
}
```

**Reconciliation.** The Jobs host runs `FinancialDocumentReconciliationProcessor` (`Jobs:FinancialDocuments:Reconciliation`: `Enabled`, `BatchSize`, `PollInterval`, `SettleDelay`, `LookBack`). Each pass selects eligible payments and renewals still missing documents inside the look-back window, respecting each tenant's activation boundary, and re-sends the same commands. It never creates documents itself, so it is idempotent and recovers requests that were deferred by missing configuration or dropped.

**Events.** `InvoiceIssued` (invoice id, public number, source type and id, billing account, settling payment when issued already paid) and `ReceiptIssued` (receipt id, public number, payment, billing account, related invoice) are written to the outbox in the issuing transaction. They carry identifiers only, never party snapshots or provider payloads.

**Overdue.** No workflow marks invoices Overdue or sends overdue notifications. The Trello card's earlier mention of overdue handling is superseded by this decision; the `Overdue` status stays available for a future, separately approved process.

**Known limits.** Overpayment is not detected because settlement compares the recorded payment amount. A draft created in one step and issued in the next can be stranded by a crash; redelivery or reconciliation issues it later.

## Deferred integration

Public/admin endpoints, historical backfill, PDF/download/email delivery, jurisdictional tax calculation, partial
settlement, refunds, reversals, chargebacks, credit notes, external-operation issuance and general accounting remain
out of scope.

## Release approval requirements

Automatic issuance stays disabled until these are approved per tenant or for the project fallback:

- Jurisdiction-specific invoice/receipt fields, numbering rules, retention, and void/correction rules.
- Production issuer identity and required recipient PII.
- The explicit zero-tax policy, rounding disclosure, and whether a purchase's agreed price is tax-inclusive.
- Whether rollback-reused sequence values or mandatory gap preservation is legally required.
- The activation instant for each issuer profile (no historical backfill).
- How external-business-operation invoices bind to a payment, and any receipt purpose beyond `OriginalVerifiedPayment`.
- Authorization scopes and privacy redaction for owner and administrative reads.
