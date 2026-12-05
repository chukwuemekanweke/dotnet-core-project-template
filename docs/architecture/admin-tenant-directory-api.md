# Administrative tenant directory API

BE-TENANT-01 adds a read-only tenant lookup so the admin portal can let an administrator pick the
tenant a subscription is allocated to (CAF-FE-016). It is the authoritative source for the tenant
selector; the selected `id` is then sent as `tenantId` to the existing allocation endpoint
(`POST /api/v1/admin/subscriptions/allocations`).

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

## Authorization

| Caller | Result |
| --- | --- |
| No or invalid access token | `401 Unauthorized` |
| Authenticated without `subscriptions.allocate` (regular users, Support Agent, Compliance Officer) | `403 Forbidden` |
| `subscriptions.allocate` (Administrator, Finance Officer) | `200 OK` |

The endpoint uses the same permission as allocation, plus the normal active-session check. It does not
need a step-up MFA proof because it is read-only; allocation itself still requires one.

## Errors

| Status | When | Body |
| --- | --- | --- |
| `400` | `limit` outside 1–100, `search` over 200 characters, or an invalid `cursor` | `ValidationProblemDetails` with errors keyed by `Limit`, `Search` or `Cursor` |
| `401` | Not authenticated | — |
| `403` | Missing `subscriptions.allocate` or the session is no longer active | — |

## Allocating to the selected tenant

Send the selected `id` as `tenantId` to `POST /api/v1/admin/subscriptions/allocations`. For a
stakeholder-owned allocation the stakeholder must belong to that tenant; otherwise the request fails with
`422`. The acting administrator is recorded separately from the affected tenant in the administrative audit
log (`actorTenantId` versus `targetTenantId`).
