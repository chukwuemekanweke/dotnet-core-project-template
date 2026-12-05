# Administrative subscription analytics

CAF-BE-023 exposes five read-only, versioned endpoints below `/api/v1/admin/subscriptions/analytics`:
`summary`, `timeline`, `renewals`, `plans` and `statuses`. All require the `subscriptions.analytics.read`
permission (Administrator and Finance Officer). Anonymous requests return `401`, authenticated users
without the permission `403`. CAF-FE-017 adds two record [drill-downs](#drill-downs), `subscriptions` and
`renewal-records`, which also require `subscriptions.read`. The reports are cross-tenant; `tenantId` narrows a report but is not an
authorization mechanism.

## Filters

Every endpoint accepts the same query parameters. Invalid values return `400` with a
`ValidationProblemDetails` body.

| Parameter | Type | Default | Rules |
|---|---|---|---|
| `from` | `yyyy-MM-dd` | `to` minus 29 days | Inclusive UTC calendar date |
| `to` | `yyyy-MM-dd` | today (UTC) | Inclusive; `from <= to`; at most 366 days in total |
| `planId` | UUID | all plans | Must not be the empty UUID |
| `ownerType` | `Tenant` \| `Stakeholder` | both | Owner type of the subscription's BillingAccount |
| `tenantId` | UUID | all tenants | Must not be the empty UUID |
| `currencyId` | UUID | all currencies | Subscriptions denominated in that currency |
| `interval` | `Day` \| `Week` \| `Month` \| `Year` | `Day` | `timeline` only |

The range becomes the half-open UTC interval `[from 00:00, to + 1 day 00:00)`. **Snapshot** metrics are
read at the last instant of `to` (`snapshotAtUtc`, e.g. `2026-11-30T23:59:59.9999999Z`). **Period**
metrics count events whose timestamp falls inside the range.

A subscription is denominated in its plan's currency, which never changes, so `currencyId` selects the
same subscriptions for every endpoint and never leaks revenue from other currencies. Unknown but
well-formed identifiers are valid filters that simply match nothing (zero-valued response).

Filter pickers resolve their options from shared lookups rather than from report results, so a currency or
tenant with no current revenue can still be selected:

- **Currencies:** `GET /api/v1/reference-data/currencies` (signed-in users with an active session) lists
  every currency the platform recognizes, including deactivated ones, with `currencyId`, `currencyCode`,
  `name`, `minorUnitExponent` and `isActive`. See [Currency directory](#currency-directory).
- **Tenants:** `GET /api/v1/admin/tenants` (`tenants.read`, which every analytics role holds). See
  [admin-tenant-directory-api.md](admin-tenant-directory-api.md). Soft-deleted tenants are not listed there,
  although their history remains in the reports.

## Metric definitions

Every metric is reconstructed from durable history, so a later cancellation, expiry, renewal or plan
repricing never changes what a past date reports.

- **Active subscriptions** (snapshot). Subscriptions that held entitlement at the snapshot instant: inside
  their entitlement window `[start, end)` and already backed by a persisted subscription period. Paid
  subscriptions in renewal grace remain active until their lifecycle ends. Pending purchases, purchases
  whose payment never succeeded, and scheduled allocations that never started are never active.
  Complimentary allocations are active (they are entitled), but carry no revenue.
- **New subscriptions** (period). Subscriptions whose first entitled instant falls inside the range. A
  replacement subscription is also new.
- **Churned subscriptions** (period). See [Churn](#churn).
- **Past-due subscriptions** (snapshot). Active subscriptions whose latest paid period, as persisted at
  the snapshot, had already ended. This is the renewal grace window, whether retries are still running or
  have been exhausted.
- **Cancel-at-period-end subscriptions** (snapshot). Active subscriptions with a period-end cancellation
  requested at or before the snapshot.
- **Successful renewals** (period). Distinct renewals that reached `Fulfilled` inside the range.
- **Failed renewals** (period). Distinct renewals that reached `Exhausted` (every retry failed) inside the
  range. A declined attempt that a later retry recovers is **not** a failed renewal.
- **Renewal success rate** (period, `summary.renewalSuccessRate` and `renewals.successRate`).
  `successful / (successful + failed) * 100`, rounded to two decimals with the shared `AnalyticsMath`
  rounding (banker's rounding at the midpoint, e.g. `3.125` becomes `3.12`). It is **`null`** when there
  are no terminal renewals in the range, because there is nothing to measure; a genuine `0` means at least
  one renewal was exhausted and none was fulfilled, and `100` means every terminal renewal was fulfilled.
  Pending, charging, retrying, awaiting-authorization, awaiting-reconciliation, cancelled and
  `FulfillmentBlocked` renewals are excluded from the denominator, so a slice with only pending renewals
  is also `null`.
- **Failed payment attempts** (period, `renewals` only). Individual declined renewal charges, counted per
  attempt.
- **Pending / awaiting-reconciliation renewals** (`renewals` only). The **current** operational backlog
  for the filtered subscriptions; these two counts do not depend on `from`/`to`.
- **MRR and ARR** (snapshot, financial). See [MRR and ARR](#mrr-and-arr).

### Churn

A subscription churns when its lifecycle ends (expired, cancelled immediately, or ended after a
period-end cancellation) and **no other subscription of the same BillingAccount holds entitlement at
that instant**. The churn instant is the effective entitlement end. Rules:

- A replacement that starts exactly when the previous subscription ends (plan switch, follow-on
  allocation) prevents churn. The replacement still counts as new.
- A gap between subscriptions counts as churn when the first one ends, and as a new subscription when the
  customer returns.
- Subscriptions that were never entitled (abandoned or unpaid purchases, lapsed allocations, allocations
  cancelled before they started) never churn.
- The replacement check uses the replacement's entitlement window at the churn instant, not its current
  status. It deliberately **ignores** `planId`, `ownerType` and `currencyId`. Filters choose which
  subscriptions are reported; a plan or currency switch on the same account is not customer churn in any
  slice. For example, a BillingAccount moving from plan A to plan B reports zero churn for
  `planId=A`.

Summary and timeline use the same definition: the sum of timeline `churnedSubscriptions` equals the
summary value for the same filters.

### MRR and ARR

- MRR sums, per subscription active at the snapshot, the price of its **single** effective paid period:
  the most recently persisted period from a paid purchase or paid renewal. Each period snapshot keeps the
  price, currency and billing interval agreed when it was bought or renewed, so repricing a plan never
  changes existing MRR. Duplicate payment or renewal deliveries never create extra periods. Two periods of
  the same subscription are never counted at the same time.
- Complimentary administrative allocations are excluded. Their period price is a nominal plan snapshot,
  not money collected. The domain has no billable-allocation concept, so no allocation contributes
  revenue.
- Normalization (`SubscriptionRevenueMath`): `Monthly` price ÷ 1, `Yearly` price ÷ 12. These are the
  only billing intervals the domain defines; there is no quarterly interval. ARR is always MRR × 12.
- Amounts are decimal minor currency units (the same units as plan prices and payments) and are not
  rounded, so yearly prices can produce fractional MRR (`1000 / 12 = 83.3333…`). Round only for display.
  See [Monetary precision](#monetary-precision).

### Currency isolation

Money is never combined or converted across currencies. Every monetary value appears in a `revenues`
array with one entry per currency (`currencyId`, `currencyCode`, `mrr`, `arr`), ordered by
`currencyCode`. The summary lists currencies with active paid revenue at the snapshot. Every timeline
bucket lists every currency that appears anywhere in that timeline, with `0` where it had no revenue, so
chart series stay aligned.

### Monetary precision

- Prices are summed per currency and billing interval in PostgreSQL, then normalized once with
  `SubscriptionRevenueMath`. Nothing is rounded per subscription, per bucket or before ARR is derived, so
  two 1 000 annual subscriptions report `2000 / 12 = 166.666…`, not `2 × 83.33`.
- ARR is always the unrounded MRR × 12, and the final timeline bucket equals the summary value for value.
- Values stay in **minor units** of their currency. Convert to major units with that currency's
  `minorUnitExponent` from the currency directory (`mrr / 10^exponent`): `2` for NGN or USD, `0` for
  zero-decimal currencies such as XOF or XAF, where minor and major units are the same. If the exponent is
  `null` the platform has no authoritative value for that code: show the minor-unit amount with its code or
  hide it, and never assume `2`.
- Fractional minor units are a reporting artefact of normalization, never money that was charged.
  Ledger, payment and plan amounts remain whole minor units, and `CurrencyMinorUnits.TryFormat` (used for
  transactional emails) deliberately refuses fractional amounts; do not reuse it for analytics display.
- JSON numbers carry the full `decimal` precision (up to 28–29 significant digits, so `1001 / 12`
  serializes as `83.41666…` with about 26 decimal places). JavaScript parses them as IEEE-754 doubles,
  which keep about 15–17 significant digits. That is ample for display rounding of realistic amounts, but parsed values should be
  treated as display data: do not re-aggregate them across currencies or expect exact equality after
  arithmetic. There is no decimal-string wire format.

## Currency directory

Report currency pickers use `GET /api/v1/reference-data/currencies`; see
[currency-directory-api.md](currency-directory-api.md) for its contract, the recognized-versus-enabled
decision and the `minorUnitExponent` rules.

## Endpoints and responses

### `GET summary`

```json
{
  "from": "2026-11-01",
  "to": "2026-11-30",
  "snapshotAtUtc": "2026-11-30T23:59:59.9999999+00:00",
  "activeSubscriptions": 182,
  "newSubscriptions": 24,
  "churnedSubscriptions": 5,
  "pastDueSubscriptions": 3,
  "cancelAtPeriodEndSubscriptions": 7,
  "successfulRenewals": 61,
  "failedRenewals": 2,
  "renewalSuccessRate": 96.83,
  "revenues": [
    { "currencyId": "…", "currencyCode": "NGN", "mrr": 1250000.0, "arr": 15000000.0 },
    { "currencyId": "…", "currencyCode": "USD", "mrr": 4991.666666666666666666666667, "arr": 59900.0 }
  ]
}
```

### `GET timeline?interval=Week`

```json
{
  "interval": "Week",
  "buckets": [
    {
      "periodStart": "2026-10-26",
      "periodEnd": "2026-11-01",
      "activeSubscriptions": 170,
      "newSubscriptions": 1,
      "churnedSubscriptions": 0,
      "successfulRenewals": 2,
      "failedRenewals": 0,
      "revenues": [ { "currencyId": "…", "currencyCode": "NGN", "mrr": 1150000.0, "arr": 13800000.0 } ]
    }
  ]
}
```

Buckets are contiguous, ordered and always present, including empty ones. `periodStart` is the
calendar-aligned start (`Week` starts on Monday, `Month` on the 1st, `Year` on 1 January), so the first
bucket may start before `from`. Events are still only counted from `from`. `periodEnd` is the bucket's
last calendar day, capped at `to` for the final bucket. Snapshot values in a bucket (`activeSubscriptions`,
`revenues`) are read at the last instant of `periodEnd`; event counts cover `[max(periodStart, from),
periodEnd]`. The final bucket therefore reconciles with `summary`. Its active count and revenues equal
the summary's, and bucket sums of new, churned, successful and failed renewals equal the summary totals.

### `GET renewals`

```json
{
  "successfulRenewals": 61,
  "failedRenewals": 2,
  "failedPaymentAttempts": 9,
  "pendingRenewals": 4,
  "awaitingReconciliationRenewals": 1,
  "successRate": 96.83
}
```

### `GET plans`

Subscriptions active at the snapshot, grouped by plan, ordered by `subscriptionCount` descending then plan
code. Counts sum to `activeSubscriptions`; `percentage` is the share of that total.

```json
{ "plans": [ { "planId": "…", "planCode": "STANDARD", "planName": "Standard", "subscriptionCount": 120, "percentage": 65.93 } ] }
```

### `GET statuses`

Every filtered subscription grouped by its recorded lifecycle status at the snapshot (from status
history, never the current status). Ordered `Pending`, `Active`, `Cancelled`, `Expired`, `Scheduled`;
statuses without subscriptions are omitted.

```json
{ "statuses": [ { "status": "Active", "subscriptionCount": 182, "percentage": 71.09 } ] }
```

`Active` here is the recorded status. It can differ slightly from `activeSubscriptions` for subscriptions
whose entitlement just ended but whose expiry has not yet been processed.

## Drill-downs

The records behind a figure, for the admin dashboard's drill-down dialog. Both endpoints take the shared
[filters](#filters) and require **both** `subscriptions.analytics.read` and `subscriptions.read`: aggregate
access never grants access to individual subscriptions, and record access alone does not open analytics.
Neither is cached.

| Endpoint | Extra parameters |
|---|---|
| `GET subscriptions` | `metric` (`Active`, `New`, `Churned`, `PastDue`, `CancelAtPeriodEnd`, `Status`; required), `status` (a lifecycle status; required with and only with `metric=Status`), `cursor`, `limit` |
| `GET renewal-records` | `outcome` (`Successful` or `Failed`; required), `cursor`, `limit` |

`limit` is 1–100 (default 20); `cursor` is the opaque `nextCursor` of the previous page. Pages are ordered
newest first (`subscriptions` by creation, `renewal-records` by completion) and include `totalCount`, the
size of the whole population.

**Reconciliation.** Membership is selected with the same predicates as the reports, in the same
repository, so for identical filters `totalCount` equals the figure: `metric=Active` equals
`activeSubscriptions` (and, with `planId`, that plan's `plans` count), `New`, `Churned`, `PastDue` and
`CancelAtPeriodEnd` their summary counts, `Status` the `statuses` count, and `outcome` the successful or
failed renewal count. A timeline bucket reconciles when `from`/`to` are the bucket's days clamped to the
range (`[max(periodStart, from), periodEnd]`). Integration tests assert each of these equalities against
the historical seed scenarios.

Membership is historical; the row fields are not. A subscription row reports the period effective at the
snapshot (`recurringPrice`, `billingInterval`, `isComplimentary` for administrative allocations), but its
`status`, cancellation, `currentPeriodEndUtc` and `nextBillingAtUtc` are **current** values. A renewal
record is one terminal renewal event (a subscription can appear more than once) with its attempt count,
the last failed attempt's code and reason (`Failed` only) and the last attempt's payment transaction and
merchant reference.

### Zero-data responses

An empty slice is a `200` with zero values, never a `404`:

```json
{
  "from": "2026-11-01", "to": "2026-11-30", "snapshotAtUtc": "2026-11-30T23:59:59.9999999+00:00",
  "activeSubscriptions": 0, "newSubscriptions": 0, "churnedSubscriptions": 0, "pastDueSubscriptions": 0,
  "cancelAtPeriodEndSubscriptions": 0, "successfulRenewals": 0, "failedRenewals": 0,
  "renewalSuccessRate": null, "revenues": []
}
```

The `renewals` endpoint likewise returns `"successRate": null` with zero counts. The rate property is always
present; it is `null`, not omitted.

The timeline still returns every bucket with zero counts and `"revenues": []`; `plans` returns
`{ "plans": [] }` and `statuses` returns `{ "statuses": [] }`.

## Frontend consumption

```ts
type Revenue = { currencyId: string; currencyCode: string; mrr: number; arr: number };
type Currency = { currencyId: string; currencyCode: string; name: string; minorUnitExponent: number | null; isActive: boolean };

const params = new URLSearchParams({ from: "2026-11-01", to: "2026-11-30", ownerType: "Tenant" });
const [summary, timeline] = await Promise.all([
  adminFetch(`/api/v1/admin/subscriptions/analytics/summary?${params}`),
  adminFetch(`/api/v1/admin/subscriptions/analytics/timeline?${params}&interval=Week`),
]);

// KPI cards: one MRR/ARR card per currency; never add amounts of different currencies.
const currencies: Currency[] = await adminFetch(`/api/v1/reference-data/currencies`);
const exponentOf = (id: string) => currencies.find((c) => c.currencyId === id)?.minorUnitExponent ?? null;
const mrrCards = summary.revenues.map((r: Revenue) => ({
  label: `MRR (${r.currencyCode})`,
  // Convert minor units with the authoritative exponent and round only here; null exponent: never assume 2.
  value: formatMinorUnits(r.mrr, r.currencyCode, exponentOf(r.currencyId)),
}));

// Renewal success rate is null when there were no terminal renewals: show a placeholder, not 0%.
const renewalRate = summary.renewalSuccessRate === null ? "No terminal renewals" : `${summary.renewalSuccessRate}%`;

// Charts: one series per currency; every bucket carries every currency of the timeline.
const labels = timeline.buckets.map((b) => b.periodStart);
const activeSeries = timeline.buckets.map((b) => b.activeSubscriptions);
const newVsChurned = timeline.buckets.map((b) => ({ x: b.periodStart, new: b.newSubscriptions, churned: b.churnedSubscriptions }));
const mrrSeries = (code: string) =>
  timeline.buckets.map((b) => b.revenues.find((r: Revenue) => r.currencyCode === code)?.mrr ?? 0);
```

Use `snapshotAtUtc` to label snapshot cards ("as of 30 Nov 2026"). Present new, churned and renewal
counts as "during the range".

### Contract change: nullable renewal success rates

`summary.renewalSuccessRate` and `renewals.successRate` changed from `number` to `number | null`. Older
responses sent `0` when no renewal had a terminal outcome, which was indistinguishable from a real 0%
success rate. Clients must:

- type both fields as `number | null` and check `=== null` before formatting;
- avoid coercions that turn `null` into `0`, such as `Number(value)`, `+value` or `value || 0`
  (`parseFloat(String(value))` gives `NaN`);
- keep treating `0` as a real result (all terminal renewals exhausted).

Other fields and metrics are unchanged.

## Querying and caching

Summary, timeline and plans share one activity projection in
`SubscriptionAnalyticsReadModelRepository`, so they cannot drift apart. Every series is aggregated in
PostgreSQL per UTC day (at most 366 rows per query), with a fixed number of no-tracking queries per
request; nothing materializes the full subscription history. Responses are cached per endpoint for 2
(summary), 5 (timeline) and 3 (breakdowns) minutes. The cache key includes every effective filter, the
interval and a metric-definition version. Cache failures fall back to PostgreSQL. Ranges ending today
therefore lag by at most one TTL.

## Limitations

- History starts at the records that exist. Activation and price-change instants are when the
  subscription period was persisted, and a few seconds may separate a paid boundary from its renewal
  period, which counts as past due for that interval.
- Churn is recognized once the lifecycle has actually ended. If expiry processing is delayed, the
  subscription stops being active at its entitlement end but appears as churn only after the expiry is
  processed.
- A `to` date in the future reports only already-known boundaries (for example scheduled cancellations).
  It does not forecast renewals.
- Billable allocations, quarterly billing, proration, refunds and exchange-rate conversion do not exist
  in the domain and are not reported.
