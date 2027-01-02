# Payment observability

[Back to README](../../README.md) ? [Dashboard JSON](../../observability/grafana/dashboards/)

Use **Payments Overview** for saved checkout activity, **Payments Operations** for HTTP, callbacks and verification, and **Payments Fulfillment** for downstream work. The dashboards use the provisioned `Loki` and `Prometheus` data sources. Follow a trace ID in `Tempo` when sampling retains the trace.

## How to read the numbers

- Overview groups by **save time**. A success today can belong to yesterday's initiation. A failed checkout counts only when the failure itself was persisted. Direct recurring charges in SubscriptionRenewalCharger have no equivalent post-save signal here. A renewal verified through the common webhook or reconciliation path can appear.
- Terminal success is 100 ? Succeeded / (Succeeded + Failed + Expired + Underpaid + Cancelled). Cancelled exists in the model but has no active transition here. The ratio is empty without terminal samples. A positive denominator with no successes yields zero. Missing events can skew both counts.
- Amounts use invariant decimal **major units** from PaymentTransaction.Amount. NGN 1500.50 stays 1500.50. Provider wire conversions happen separately. Initiated sums use Initiated only. Successful sums use Succeeded only, always grouped by currency. Loki unwraps as floating point. Use accounting records for exact reconciliation.
- Jobs normally checks up to 50 Initiated transactions aged 5 minutes to 48 hours every 30 seconds with a 2-minute recheck delay. A Processing response reports a stale check, possibly one of many. Repeat means a prior recorded check, regardless of result. A thrown verification can abort the batch without recording a check. No query estimates live backlog, distinct repeat offenders, payments older than the scan window or confirmed payments awaiting fulfillment.
- Fulfillment shows independent counts. A confirmation may precede the selected range, a retry may follow it, and underpaid wallet funding can credit just the collected amount. Renewal activations also count. Delivery duration includes inbox lookup and save, excluding queue time. There is no cohort percentage or end-to-end duration.
- These are best-effort operational observations. Saves and exports are separate. A crash, lost logs, concurrent writers, replay or exporter duplication can distort results. Existing duplicate guards suppress known repeats. The dashboards do not deduplicate log delivery or add a persistence mechanism.

## Panel sources

CustomTelemetryContext adds activity events and writes JSON logs with `custom_event_name`. Dots in property keys become underscores. The new events use bounded categories and numeric observations. No metric labels are added.

| Panel group | Event or instrument | Emission and interpretation |
| --- | --- | --- |
| Activity, totals, terminal rate, source, confirmations | `payment.saved` | PaymentInitiationService after checkout save or correlated failure cleanup, ProcessBachsWebhookHandler after verified terminal save, PaymentReconciliationService after successful batch save. Fields are provider, currency_code, payment_intent, outcome, origin and amount_major. Pending checks and duplicate receipts never add volume. |
| Outbound HTTP counts, rates, failures, mean, p95, p99 | `payment.provider.request` | PaymentRequestTelemetryHandler around each named client call, including any internal retry policy, through response headers. Fields are provider, outcome and duration_ms. 2xx is Success. HttpError, Timeout (408, 504 or explicit timeout exception) and Exception are failures. Both percentages exclude CancelledOrTimeout because the client links caller and timeout tokens. A 2xx can still carry a declined payment. |
| Webhook entries and decisions | `payment.webhook.started`, `payment.webhook.result` | PaymentWebhookTelemetry wraps Bachs, Credo and SafeHaven handlers. Provider and result distinguish Persisted, InvalidSignature, UnidentifiedTransaction, Duplicate, Cancelled and Exception. Persisted is a receipt decision, including supported non-payment events. Ignored receipts may also be stored. |
| Webhook save failures | `payment.webhook.save_failed` | A non-cancellation exception saving the inbox or associated changes. Included in handler exceptions, so do not sum these panels. |
| Stale polls, repeat checks, failures and p95 | `payment.reconciliation.check` | Jobs verification return or exception before batch save. Fields are provider, outcome, repeat_check and duration_ms. The separate saved reconciliation panel uses payment.saved with origin reconciliation. |
| Wallet and subscription delivery totals, trends and p95 | `payment.fulfillment.started`, `payment.fulfillment.result` | BaseMessageHandler for CreditWalletCommand and ActivateSubscriptionCommand. One attempt per entry. Outcome is Completed after successful inbox save, Duplicate for inbox or business replay, Blocked for entitlement conflicts or blocked activation, Failed for exceptions or Cancelled for cancellation. A purchase may have saved before a later inbox failure. Result fields include payment_intent and duration_ms. |
| Inbound rate, p95, 5xx and webhook 400/401 | `http_server_request_duration_seconds_count` and `_bucket` | ASP.NET Core Prometheus histogram on WebAPI. Rate by http_route, response class via http_response_status_code, p95 by le. Includes malformed requests rejected before handler entry. |

The legacy events remain available. PaymentInitiationService emits `payment.initiated` and `payment.initiation_failed`. Provider-specific handlers emit subsets of `payment.webhook.received`, `payment.webhook.persisted` and `payment.webhook.persistence_failed`. The last can include rejected or duplicate callbacks. Jobs emits `payment.reconciliation.confirmed` and `payment.reconciliation.failed` before persistence. SuccessfulPaymentConfirmedHandler queues commands and emits `payment.credit_wallet` or `payment.activate_subscription`. CreditWalletHandler emits `payment.wallet.created` and `payment.wallet.credited`. ActivateSubscriptionHandler emits `payment.subscription.activated` or subscription purchase/renewal fulfillment-blocked events. These signals are useful for investigation and can precede the final inbox save.

## Local checks

From the root, start monitoring only with the following command. To produce live traffic, also run the local hosts and dependencies with sandbox provider configuration as described in the [README](../../README.md).

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml --profile local up -d grafana otel-collector
```

1. Open [Grafana](http://localhost:3000), search for Payments and select All. Use a sandbox wallet checkout and subscription purchase. Confirm the checkout appears before the verified outcome. Repeat a callback and compare receipt decisions with saved counts. Check currency series separately.
2. Check the provider, currency and intent selections individually and together. Service selects the emitting host. Inbound HTTP panels always use the WebAPI scrape job. Fulfillment lacks provider and currency on command deliveries. The local stack has no reliable shared environment dimension.
3. In Explore, start with `{service_name=~"BackendProjectTemplate[.](WebAPI|Consumer|Jobs)"} |= "payment.saved"`. Generated projects substitute the service prefix and the `backend-template-webapi` scrape job. Expand structured metadata for trace_id and search Tempo for that ID. Consumer spans include `SuccessfulPaymentConfirmed_process`, `CreditWalletCommand_process` and `ActivateSubscriptionCommand_process`. HTTP spans come from ASP.NET Core and HttpClient instrumentation.
4. For missing samples, widen the interval and check collector logs, OTLP settings and [Prometheus targets](http://localhost:9090/targets). Empty series alone cannot prove inactivity. Check Grafana query inspector for parser, datasource or series-limit errors. Narrow a busy interval before retrying. Tail sampling may discard normal traces even when logs arrive.
