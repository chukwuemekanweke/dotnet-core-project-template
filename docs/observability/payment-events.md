# Payment observability

[Documentation index](../../README.md) ? [Provisioned dashboards](../../observability/grafana/dashboards/)

Use the dashboards to diagnose activity and failures. Logs are best effort. Use persisted payment and financial records for transaction state and accounting.

## Overview

The existing telemetry context writes JSON to Loki and attaches events to the current activity. Filter by provider, currency and intent. All includes older observations missing a dimension. A specific selection requires that field.

| Event | Emission point | Meaning |
| --- | --- | --- |
| `payment.initiated` | PaymentInitiationService after save | Checkout created. Includes provider, currency_code, payment_intent and amount_major. |
| `payment.initiation_failed` | Same service after correlated failure cleanup saves | An initiation failure, separate from provider verification. Unpersisted attempts may have no event. |
| `payment.webhook.persisted` | Provider webhook handlers after save | Bachs verified collections now include intent, currency, amount and terminal_state. A pending check has an empty terminal state. Other receipts do not establish payment success. |
| `payment.reconciliation.confirmed` and `payment.reconciliation.failed` | PaymentReconciliationService **before** the Jobs batch save | Provider decisions with terminal_state, provider, intent, currency and amount. A failed batch can repeat a decision. |

**Observed success** is 100 ? Succeeded / (Succeeded + Failed + Expired + Underpaid + Cancelled) across terminal verification events in the selected interval. Cancelled is reserved by the model. No terminal observations means no result. A positive denominator without successes gives zero. The Failed stat excludes expirations and underpayments. Initiations, pending checks and duplicate receipts do not enter the ratio. Earlier checkouts can resolve in this interval. Direct recurring charges outside these paths are excluded.

`amount_major` is invariant decimal text from PaymentTransaction.Amount. NGN 1500.50 means 1500.50 naira. Initiated and observed successful amounts are separate and grouped by currency, provider and intent. Loki sums floating-point samples and skips older events lacking amounts. Lost, repeated or pre-save events can skew totals. These counts cannot measure a payment cohort or current backlog.

## Operations

- **Inbound** uses the WebAPI Prometheus histogram `http_server_request_duration_seconds` by http_route and http_response_status_code. Webhook rates include requests rejected before a handler runs.
- **Outbound** uses the existing `http_client_request_duration_seconds` histogram by server_address on WebAPI and Consumer. Both histograms use `_count` for requests per second and `_bucket` for p95 seconds. The client panels match the three default sandbox hosts. Adjust the host matcher for custom endpoints. Retries are HTTP attempts. HTTP success does not confirm payment. Check error_type when present and inspect HttpClient spans in Tempo for timeouts and transport errors. Jobs is outside the local scrape configuration.
- **Webhook diagnostics** supplement the intake rates. Look for Credo and SafeHaven `payment.webhook.received` (after duplicate checks, before save), `payment.webhook.persisted` and `payment.webhook.persistence_failed`. The last describes rejection, including invalid_signature and transaction_not_found_or_unmapped_status. Duplicate IDs use duplicate_processing and have a separate panel. Bachs duplicate and ignored branches have no equivalent rejection event. Inspect API errors and traces for exceptions. These events cannot count database failures.
- **Reconciliation** groups terminal observations by provider and state. A Processing reply produces neither outcome. The dashboard cannot identify distinct repeat offenders or all stale transactions.

## Fulfillment

SuccessfulPaymentConfirmedHandler stages commands and emits `payment.credit_wallet` or `payment.activate_subscription`. CreditWalletHandler emits `payment.wallet.created` for a new wallet and `payment.wallet.credited` after applying the credit. ActivateSubscriptionHandler emits `payment.subscription.activated` for purchase or renewal. The blocked panel uses `subscription.purchase.fulfillment_blocked` and `subscription.renewal.fulfillment_blocked`.

Command and effect counts are independent. Delays, retries, idempotent exits and partial wallet settlement prevent a reliable completion percentage. Events can precede final inbox persistence. Inspect `CreditWalletCommand_process` and `ActivateSubscriptionCommand_process` error spans for thrown failures. No durable inbox count or end-to-end latency is inferred.

## Local verification

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d grafana otel-collector
```

1. Start the local application hosts using the [README](../../README.md). Open [Grafana](http://localhost:3000) and search for Payments. Check [scrape targets](http://localhost:9090/targets).
2. Initiate a sandbox checkout, verify a success and a failure, replay a callback and check downstream wallet or subscription events. Compare All and individual filters. Confirm currencies stay separate and replays do not create additional Bachs terminal events.
3. In Loki Explore, use `{service_name="BackendProjectTemplate.WebAPI"} |= "payment."`. Use the generated project prefix when applicable. Expand trace_id and search in Tempo if the trace survived [sampling](tail-sampling.md). For missing samples, check the selected interval, OTLP export and collector logs. Empty results alone cannot prove zero activity. Use the panel inspector for query and connection errors.
