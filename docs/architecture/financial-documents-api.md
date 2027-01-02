# Invoice and Receipt Frontend API

Read contracts for customer and administrative invoices and receipts (BE-DOC-03). Documents are issued automatically by the backend after a payment is verified (see [financial-documents.md](financial-documents.md)); these endpoints only read them. Errors use the RFC 9457 contract in [api-error-contract.md](api-error-contract.md).

**Invoice payment is not available from the frontend.** There is no pay or payment-initialization endpoint for invoices, and `payment.isPayable` is always `false` today. Outstanding renewal invoices are collected automatically from the saved card. See [Payment eligibility](#payment-eligibility).

## Conventions

- Every route needs `X-Tenant-Id` and an active-session bearer token.
- All amounts are **actual currency amounts**: `12500.00` NGN means ₦12,500.00, as everywhere else in the API (billing history included). Format them with `currencyCode` and that currency's `decimalPlaces` from the currency directory. Responses carry no unit or exponent metadata.
- Timestamps are UTC ISO 8601. Date filters are half-open `[from, to)`: `issuedFromUtc` is inclusive and `issuedToUtc` is exclusive. `to` must be later than `from`.
- Enum query values are case-sensitive names, for example `Overdue`. Numeric enum values are rejected.
- Lists use cursor pagination. `limit` is 1–100 (default 20). Responses carry `items` and `nextCursor`. To get the next page, send `nextCursor` back as `cursor` with the same filters and sort. `nextCursor` is `null` on the last page. Cursors are opaque and tied to the sort that issued them, so a cursor sent with a different `sortBy` or `sortDirection` is rejected with `400`. Lists carry no total count.
- Invalid query values return `400` `validation_failed` with field errors; unrecognized parameter names are ignored.

## Endpoints

| Method and route | Who | Purpose |
| --- | --- | --- |
| `GET /api/v1/invoices` | Signed-in customer | The caller's issued invoices |
| `GET /api/v1/invoices/{invoiceId}` | Signed-in customer | Invoice detail |
| `GET /api/v1/receipts` | Signed-in customer | The caller's receipts |
| `GET /api/v1/receipts/{receiptId}` | Signed-in customer | Receipt detail |
| `GET /api/v1/admin/invoices` | `financial-documents.read` | Cross-tenant invoice search |
| `GET /api/v1/admin/invoices/{invoiceId}` | `financial-documents.read` | Admin invoice detail |
| `GET /api/v1/admin/receipts` | `financial-documents.read` | Cross-tenant receipt search |
| `GET /api/v1/admin/receipts/{receiptId}` | `financial-documents.read` | Admin receipt detail |

`financial-documents.read` is held by Administrator, FinanceOfficer and SupportAgent. ComplianceOfficer does not hold it. Read it from `GET /api/v1/authentication/me/permissions` to show or hide the Admin Portal invoices and receipts screens. The admin routes are read-only and need no step-up MFA.

### Customer access

A customer sees documents for billing accounts it may access in its own tenant: its own stakeholder account and its tenant's organization account. Ownership is decided on the server from the signed-in user. Neither the tenant header nor any query value can widen it. A document that does not exist and a document the caller may not read both return the same `404`. Customers never see draft invoices.

## Customer invoice list

`GET /api/v1/invoices`

| Parameter | Values |
| --- | --- |
| `billingAccountOwnerType` | `Stakeholder` or `Tenant`. Omit it to list every accessible account. |
| `status` | Display status: `Issued`, `Overdue`, `Paid` or `Void`. `Draft` is rejected. |
| `issuedFromUtc`, `issuedToUtc` | Issue-date range |
| `cursor`, `limit` | Cursor pagination |

Customer lists are always sorted by issue date, newest first, with the ID as a tie-breaker.

```json
{
  "items": [
    {
      "id": "019b0c1e-...",
      "number": "INV-2026-000041",
      "description": "Pro plan (Monthly)",
      "status": "Issued",
      "displayStatus": "Overdue",
      "isOverdue": true,
      "sourceType": "SubscriptionRenewal",
      "billingAccountOwnerType": "Stakeholder",
      "currencyCode": "NGN",
      "subtotal": 12500.00,
      "totalDiscount": 0,
      "taxAmount": 0,
      "total": 12500.00,
      "amountPaid": 0,
      "amountDue": 12500.00,
      "issuedAtUtc": "2026-12-01T09:00:00Z",
      "dueAtUtc": "2026-12-08T09:00:00Z",
      "paidAtUtc": null,
      "voidedAtUtc": null,
      "payment": {
        "isPayable": false,
        "availability": "AutomaticCollection",
        "automaticCollection": {
          "renewalStatus": "RetryScheduled",
          "nextAttemptAtUtc": "2026-12-12T09:00:00Z",
          "collectionDeadlineUtc": "2026-12-08T09:00:00Z"
        }
      },
      "receipt": null,
      "subscription": {
        "subscriptionId": "019...",
        "subscriptionPurchaseId": null,
        "subscriptionRenewalId": "019...",
        "planCode": "PRO",
        "planName": "Pro",
        "billingInterval": "Monthly",
        "periodStartUtc": "2026-12-08T09:00:00Z",
        "periodEndUtc": "2027-01-08T09:00:00Z"
      }
    }
  ],
  "nextCursor": null
}
```

## Customer invoice detail

`GET /api/v1/invoices/{invoiceId}` returns the summary fields plus:

- `issuer` and `recipient`: snapshots taken at issue time (`name`, address lines, `city`, `region`, `postalCode`, `countryCode`, `email`, `phone`, `taxIdentifier`). They never change after issue. Render them as stored and do not refresh them from the profile.
- `lines[]`: `sequence`, `description`, `quantity`, `unitAmount`, `discount`, `subtotal`, `taxPolicyType`, `taxCode`, `taxRate`, `taxAmount`, `total`.
- `taxBreakdown[]`: lines grouped by `taxPolicyType`, `taxCode` and `taxRate`, each with `taxableAmount` and `taxAmount`.
- `settlement`: for a paid invoice, the payment that settled it (`providerName`, `methodType`, `merchantReference`, `completedAtUtc`); otherwise `null`.
- `receipt`: `{ id, number }` of the receipt for the settling payment, or `null`.

Errors: `404` `invoice_not_found`.

## Customer receipts

`GET /api/v1/receipts` accepts `billingAccountOwnerType`, `source` (`SubscriptionPurchase`, `SubscriptionRenewal` or `WalletTopUp`), `issuedFromUtc`, `issuedToUtc`, `cursor` and `limit`. It is sorted newest first.

```json
{
  "id": "019...",
  "number": "RCT-2026-000038",
  "description": "Wallet funding",
  "source": "WalletTopUp",
  "billingAccountOwnerType": "Stakeholder",
  "currencyCode": "NGN",
  "amountReceived": 50.00,
  "issuedAtUtc": "2026-12-11T10:00:05Z",
  "paidAtUtc": "2026-12-11T10:00:00Z",
  "payment": {
    "providerName": "SafeHaven",
    "methodType": "BankTransfer",
    "merchantReference": "pay_019...",
    "completedAtUtc": "2026-12-11T10:00:00Z"
  },
  "invoice": null,
  "subscription": null,
  "walletTransactionId": "019..."
}
```

`GET /api/v1/receipts/{receiptId}` adds `issuer`, `recipient` and `invoiceBreakdown`.

- **Subscription receipt (UserReceiptDetail):** `invoice` is `{ id, number }` and `invoiceBreakdown` holds `subtotal`, `totalDiscount`, `taxAmount`, `total`, `lines` and `taxBreakdown`, copied from the settled invoice.
- **Wallet top-up receipt:** `invoice` and `invoiceBreakdown` are `null`. Render `description` and `amountReceived` as the single line, and use `walletTransactionId` to link to the wallet transaction.

`invoice` can also be `null` for a subscription receipt that was issued before its invoice. Always treat it as optional.

Errors: `404` `receipt_not_found`.

## Admin invoice search

`GET /api/v1/admin/invoices`

| Parameter | Meaning |
| --- | --- |
| `status` | `Draft`, `Issued`, `Overdue`, `Paid` or `Void`. Drafts are listed only when `status=Draft`. |
| `overdue` | `true` lists only overdue invoices; `false` excludes them. |
| `number` | Case-insensitive "contains" match on the invoice number (max 50 characters) |
| `customer` | Case-insensitive "contains" match on recipient name or email, or the billing account display name (max 200) |
| `tenantId`, `billingAccountId`, `stakeholderId` | Exact filters. `stakeholderId` matches that stakeholder's own accounts. These narrow the results and never grant access. |
| `sourceType` | `SubscriptionPurchase`, `SubscriptionRenewal` or `ExternalBusinessOperation` |
| `currencyCode` | ISO 4217, for example `NGN`; case-insensitive |
| `issuedFromUtc`/`issuedToUtc`, `dueFromUtc`/`dueToUtc`, `paidFromUtc`/`paidToUtc` | Half-open ranges |
| `sortBy` | `IssuedAt` (default), `DueAt`, `PaidAt`, `Total` or `Number` |
| `sortDirection` | `Descending` (default) or `Ascending` |
| `cursor`, `limit` | Cursor pagination. The cursor must come from a page with the same `sortBy` and `sortDirection`. |

Sorting is stable: the sort key, then the ID in the same direction. Invoices without a value for the sort key (for example, an unpaid invoice under `PaidAt`, or a draft under `Number`) come last when ascending and first when descending. Walking every page returns each matching document exactly once.

Items are the customer summary plus `tenantId`, `billingAccountId`, `customerName` and `customerEmail`. `number` is `null` for drafts.

`GET /api/v1/admin/invoices/{invoiceId}` (AdminInvoiceDetail) also returns:
- `billingAccountDisplayName`, `createdAtUtc`, `lastStatusTransitionAtUtc`;
- `voidReason`, `voidedBy`, `documentVersion`;
- `sourcePaymentTransactionId`;
- `settlement`, which additionally carries `paymentTransactionId` and `providerReference` for reconciliation.

## Admin receipt search

`GET /api/v1/admin/receipts` accepts these parameters:
- `number`, `customer`, `tenantId`, `billingAccountId`, `stakeholderId`, `currencyCode`;
- `source`;
- `issuedFromUtc`/`issuedToUtc`, and `paidFromUtc`/`paidToUtc` (the verified payment time);
- `sortBy`: `IssuedAt` (default), `PaidAt`, `Amount` or `Number`;
- `sortDirection`, `cursor`, `limit`.

Detail adds `billingAccountDisplayName`, `documentVersion`, and payment `paymentTransactionId` and `providerReference`.

Raw provider payloads, card or account details and internal reconciliation data are never returned, including to admins.

## Status mapping

`status` is the stored lifecycle state. `displayStatus` is what to show.

| `displayStatus` | Meaning | `amountDue` | `amountPaid` |
| --- | --- | --- | --- |
| `Draft` | Admin only; not yet issued and has no number | 0 | 0 |
| `Issued` | Awaiting payment, not past due | total | 0 |
| `Overdue` | Awaiting payment and `dueAtUtc` has passed (`isOverdue: true`) | total | 0 |
| `Paid` | Settled in full | 0 | total |
| `Void` | Cancelled; nothing is owed | 0 | 0 |

The server derives `Overdue` when the request runs, from `dueAtUtc`. No background job changes it, so a stored `status` of `Issued` can be shown as `Overdue`. Paid, void and draft invoices are never overdue. Only full settlement exists: there are no partial payments.

Receipts have no status. A receipt exists only for a verified, completed payment.

## Payment eligibility

`payment` is separate from the display status:

- `isPayable` (boolean): always `false` in this release. Never show a "Pay now" action.
- `availability` (reason code):

| `availability` | Show |
| --- | --- |
| `NotIssued` | Draft (admin only) |
| `Paid` | Paid; link the receipt |
| `Void` | Cancelled; no payment needed |
| `SettlementPending` | Payment received; the invoice will be marked paid shortly |
| `PaymentInProgress` | A charge is being processed; do not offer a retry |
| `AutomaticCollection` | The saved card will be charged automatically. Show `automaticCollection.nextAttemptAtUtc`. |
| `PaymentMethodRequired` | Automatic collection is waiting for a valid payment method (no self-service update exists yet) |
| `CollectionEnded` | Automatic collection has stopped for this renewal |
| `NotSupported` | No payment path; contact support |

- `automaticCollection`: `renewalStatus`, `nextAttemptAtUtc` and `collectionDeadlineUtc` while a renewal invoice is outstanding; otherwise `null`.

New `availability` values may be added; treat unknown values like `NotSupported`.

**Payment initialization response:** none. No invoice pay endpoint exists. A customer-initiated charge cannot yet be reconciled to an invoice:
- A purchase invoice is issued only after its payment has already succeeded.
- A renewal invoice can be settled only by a merchant-initiated renewal attempt on the saved recurring authorization.

When a pay action ships, it will flip `isPayable` and document its own initialization contract.

### Frontend handling by scenario

- **Issued and payable invoice:** not reachable today, because `isPayable` is never `true`. Build the UI on `isPayable` so the button appears only when the server says so.
- **Overdue but payable invoice:** same as above. Show the overdue badge from `displayStatus`, `amountDue`, and the `automaticCollection` next attempt.
- **Overdue and non-payable invoice:** today's reality. Show "Overdue", `amountDue` and a message from `availability`, for example "We'll retry your card on {nextAttemptAtUtc}" or "Payment processing". Do not show a pay button.
- **Paid invoice:** show "Paid", `paidAtUtc` and `settlement` details, and link `receipt.id` when it is present. If `receipt` is `null`, show "Receipt being prepared".
- **Void invoice:** show "Void" with `voidedAtUtc`, amount due 0, and no payment actions.
- **Successful payment whose receipt is not yet issued:** documents are created asynchronously, seconds after payment success, and retried by reconciliation. `receiptId` and `receiptNumber` stay `null` on purchase status, billing history and wallet top-up detail until then. Show "Receipt being prepared" and refetch later. Never fabricate a number.
- **Wallet top-up receipt without an invoice:** expected. `invoice` and `invoiceBreakdown` are `null` and `source` is `WalletTopUp`.
- **Payment attempt already in progress:** `availability` is `PaymentInProgress`. Show a processing state and poll the invoice. No retry action exists.

## Document references on existing endpoints

These fields are added and nullable, and existing fields are unchanged:

| Endpoint | Added fields |
| --- | --- |
| `GET /api/v1/subscriptions/purchases/{purchaseId}` | `invoiceId`, `invoiceNumber`, `receiptId`, `receiptNumber` |
| `GET /api/v1/subscriptions/billing-history` (per item) | `invoiceId`, `invoiceNumber`, `receiptId`, `receiptNumber` |
| `GET /api/v1/payments/wallet-transactions/top-ups/{walletTransactionId}` | `receiptId`, `receiptNumber` |

The references point only at issued documents in the caller's own context, so they are safe to link to the customer detail routes:
- A failed renewal attempt references its renewal invoice but has no receipt.
- Wallet top-ups never reference an invoice.

The wallet transactions list is not enriched; open the top-up detail instead.

## Errors

| Status | Code | When |
| --- | --- | --- |
| 400 | `validation_failed` | Invalid or mismatched cursor, limit out of range, unknown enum, sort or currency, inverted date range, or `status=Draft` on a customer route |
| 401 | `authentication_required` / session codes | Missing or revoked session |
| 403 | `forbidden` | Admin route without `financial-documents.read` |
| 404 | `invoice_not_found` / `receipt_not_found` | Missing, or not readable by the caller |

## Not supported yet

- Customer invoice payment and its initialization contract.
- Self-service payment-method updates for renewals.
- Admin summary totals (Invoiced, Collected, Outstanding and Overdue cards in the AdminInvoices design); compute nothing client-side from one page.
- PDF download or email delivery.
- Partial payments, refunds, credit notes.
- Overdue notifications.
- Document references on the wallet transactions list.

[Documentation index](../../README.md#documentation)
