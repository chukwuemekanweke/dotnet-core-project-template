# Payments and billing

Use the generic payment initiation path for wallet top-ups. Subscriptions use the [purchase API](subscription-billing-api.md) to resolve a billing account, price and currency on the server. First-party amounts are decimal major units. Validate currency precision before provider-specific wire conversion.

```mermaid
flowchart TD
    A["Wallet top-up or subscription purchase"] --> B["Initiate provider checkout"]
    B --> C["Initiated payment"]
    C --> D["Jobs verifies eligible stale payments"]
    C --> E["Bachs collection callback and verification"]
    D --> F{"Verified result"}
    E --> F
    F -->|Processing| C
    F -->|Succeeded| G["SuccessfulPaymentConfirmed via outbox"]
    F -->|Failed or expired| H["Unsuccessful conclusion"]
    F -->|Underpaid| I["Apply underpayment rules"]
    G --> J["Consumer queues credit or activation"]
    J --> K["Consumer applies business effect"]
```

Bachs, Credo and SafeHaven have [provider-specific clients](../../src/BackendProjectTemplate.Infrastructure/Payments). Check enabled provider, currency and intent combinations. A browser redirect cannot confirm payment. Credo and SafeHaven handlers record inbox decisions. Supported Bachs callbacks trigger provider verification. Invalid signatures, unmatched references and duplicate receipts require different support responses. See [Bachs details](../integrations/bachs-payments.md).

Jobs revisits eligible Initiated transactions. A successful verification publishes a confirmation for downstream fulfillment. A terminal underpayment may credit only the amount collected for a wallet. It does not activate a subscription. Subscription activation also checks entitlement conflicts. For renewals, follow the Consumer renewal charger and its scheduled reconciliation separately from checkout.

Use [payment analytics](payment-analytics.md) for persisted reporting, [payment events](../observability/payment-events.md) for operational investigation and [financial documents](financial-documents.md) for invoice and receipt rules.

[Documentation index](../../README.md#documentation)
