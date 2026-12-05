# Currency directory API

`GET /api/v1/reference-data/currencies` lists every currency the platform recognizes, with the metadata a
client needs to label and display amounts. It was added for the subscription analytics currency filter
(CAF-FE-017), which must offer currencies that only appear in history, but it is general reference data and
any authenticated screen can reuse it.

## Route

The endpoint sits with the existing reference-data endpoints (`/api/v1/reference-data/countries` and
`/api/v1/reference-data/languages`) instead of at `/api/v1/currencies`, so all catalog lookups share one
versioned prefix.

## Authorization

| Caller | Result |
| --- | --- |
| No or invalid access token | `401 Unauthorized` |
| Signed-in user whose session is no longer active | `403 Forbidden` |
| Any signed-in user with an active session | `200 OK` |

Unlike the anonymous country list, the directory requires the `RequireActiveSession` policy: its consumers
are authenticated screens and it includes deactivated platform configuration. It needs no administrative
permission because it contains no tenant, customer, payment-provider or credential data.

## Response

```json
[
  { "currencyId": "…", "currencyCode": "NGN", "name": "Naira", "minorUnitExponent": 2, "isActive": true },
  { "currencyId": "…", "currencyCode": "XOF", "name": "West African CFA franc", "minorUnitExponent": 0, "isActive": true },
  { "currencyId": "…", "currencyCode": "ABC", "name": "Example", "minorUnitExponent": null, "isActive": false }
]
```

| Field | Meaning |
| --- | --- |
| `currencyId` | Stable id. This is the value report and payment filters accept as `currencyId`. |
| `currencyCode` | Upper-case ISO 4217 alphabetic code. |
| `name` | Display name from the platform catalog. |
| `minorUnitExponent` | ISO 4217 minor-unit exponent, or `null` when the platform has no authoritative value for the code. |
| `isActive` | The catalog's own platform flag. Not payment eligibility. |

Items are ordered by `currencyCode`, then `currencyId`. An empty catalog returns `[]`. The list is read from
PostgreSQL on every request (a handful of rows) rather than cached, so a deactivation shows immediately.

## Recognized, enabled and historically used

- **Recognized** currencies are every row in the platform catalog (`payments.Currencies`), active or
  deactivated. That is what this endpoint returns, so a currency referenced by old plans, payments or
  analytics stays resolvable with no current plan or revenue.
- **Enabled** is the catalog's `isActive` flag. Whether a customer can actually pay in a currency also
  depends on active country mappings and enabled payment-provider configurations, which this endpoint does
  not expose. Never treat an item here as proof that payments are possible.
- **Historically used** currencies are a subset of recognized ones: the application never hard-deletes a
  currency, and deactivation keeps it listed. A soft-deleted row is treated as no longer recognized and is
  omitted.

## Minor-unit exponent

`minorUnitExponent` comes from `CurrencyMinorUnits`, the single authoritative exponent table that
transactional email formatting also uses. There is no second hard-coded mapping. A code missing from that
table is returned with `"minorUnitExponent": null`; it is never defaulted to `2`. Clients should then show
the raw minor-unit amount with its code, or hide it, rather than guessing. When a new currency is added to
the catalog, add its exponent to `CurrencyMinorUnits` in the same change.

Amounts across the API are in minor units. Convert for display with `amount / 10^minorUnitExponent`:
`2` for NGN or USD, `0` for zero-decimal currencies such as XOF and XAF (minor and major units are the same).
Analytics amounts can carry fractional minor units; see
[subscription-analytics.md](subscription-analytics.md#monetary-precision).
