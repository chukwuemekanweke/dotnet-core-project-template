# Administrative tenant directory API

BE-TENANT-01 adds a read-only tenant lookup so the admin portal can let an administrator pick the
tenant a subscription is allocated to (CAF-FE-016). It is the authoritative source for the tenant
selector; the selected `id` is then sent as `tenantId` to the existing allocation endpoint
(`POST /api/v1/admin/subscriptions/allocations`). The subscription analytics screens (CAF-FE-017) reuse
the same lookup for their `tenantId` filter.

## Tenant scope

All administrators are platform operators with global tenant scope. An administrator's own tenant
never limits which tenants they can search or allocate to; access is decided only by granular
permissions. There are no tenant-scoped administrators.

## Endpoint

`GET /api/v1/admin/tenants`

| Query parameter | Type | Default | Rules |
| --- | --- | --- | --- |
| `search` | string | none | Optional. Case-insensitive "contains" match on the tenant name. Leading and trailing whitespace is trimmed; empty or whitespace-only means no filter. `%`, `_` and `\` are matched literally. At most 200 characters. |
| `limit` | integer | `20` | 1–100 inclusive. |
| `cursor` | string | none | Opaque value from a previous response's `nextCursor`. Do not build or modify it. |

### Example

```http
GET /api/v1/admin/tenants?search=acme&limit=20
Authorization: Bearer <access token>
```

```json
{
  "items": [
    { "id": "019ad139-1f48-7000-8000-000000000001", "name": "Acme Holdings" },
    { "id": "019ad139-1f48-7000-8000-000000000007", "name": "Acme Holdings" }
  ],
  "nextCursor": "eyJOYW1lIjoiQWNtZSBIb2xkaW5ncyIsIlRlbmFudElkIjoiLi4uIn0="
}
```

Each item has only `id` and `name`. Brand keys, branding and any other tenant data are not exposed.
Display names are not unique, so the frontend must key selections on `id` and should show enough
context (for example the id) when two tenants share a name.

## Ordering and pagination

Results are sorted by `name`, then `id`, so the order is stable even for duplicate names. Pagination is
keyset based: pass `nextCursor` back as `cursor` with the same `search` to get the next page. A `null`
`nextCursor` means there are no more results. For an unchanged dataset, walking every page returns each
tenant exactly once. A no-match search returns `200` with an empty `items` array.

A cursor belongs to a result position, not to a search: when the search text changes, start again without
a cursor.

## Eligibility

Only tenants that can receive a subscription allocation are listed: soft-deleted tenants are excluded,
which matches the tenant check the allocation endpoint applies. Allocating to a tenant that does not exist
or was deleted returns `404`.

This is a known limitation for analytics: a tenant that was soft-deleted cannot be picked here, even though
its historical subscriptions still appear in cross-tenant analytics and a known id still works as an
analytics `tenantId` filter. The directory deliberately keeps one eligibility rule rather than widening it
for reporting, because a broader list would also be offered to allocation screens. A historical tenant
lookup, if needed, should be a separate, explicitly read-only option and is not part of this API.

## Authorization

| Caller | Result |
| --- | --- |
| No or invalid access token | `401 Unauthorized` |
| Authenticated without `tenants.read` or `subscriptions.allocate` (regular users, Support Agent, Compliance Officer) | `403 Forbidden` |
| `tenants.read` (Administrator, Finance Officer) | `200 OK` |
| `subscriptions.allocate` only (existing allocation callers) | `200 OK` |

The endpoint uses the `TenantDirectoryRead` policy: the dedicated `tenants.read` permission, or
`subscriptions.allocate` so allocation callers keep working, plus the normal active-session check.
`tenants.read` is a lookup permission only: it does not allow allocating subscriptions or reading
analytics, and `subscriptions.analytics.read` alone does not open the directory. Every role that can read
subscription analytics also holds `tenants.read`. The directory stays platform-wide; there is no tenant
parameter that could grant access, and an analytics `tenantId` only narrows a report. The endpoint does
not need a step-up MFA proof because it is read-only; allocation itself still requires one.

`tenants.read` is a code-defined permission. Deploying the WebAPI is enough for it to take effect, because
permissions are evaluated from `RolePermissionMappings` on every request; the DatabaseMigrator's role-claim
reconciliation also records it on the Administrator and Finance Officer roles. No schema migration is
involved.

## Errors

| Status | When | Body |
| --- | --- | --- |
| `400` | `limit` outside 1–100, `search` over 200 characters, or an invalid `cursor` | `ValidationProblemDetails` with errors keyed by `Limit`, `Search` or `Cursor` |
| `401` | Not authenticated | — |
| `403` | Missing both `tenants.read` and `subscriptions.allocate`, or the session is no longer active | — |

## Allocating to the selected tenant

Send the selected `id` as `tenantId` to `POST /api/v1/admin/subscriptions/allocations`. For a
stakeholder-owned allocation the stakeholder must belong to that tenant; otherwise the request fails with
`422`. The acting administrator is recorded separately from the affected tenant in the administrative audit
log (`actorTenantId` versus `targetTenantId`).

[Documentation index](../../README.md#documentation)
