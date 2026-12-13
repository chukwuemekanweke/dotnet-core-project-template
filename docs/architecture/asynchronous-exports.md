# Asynchronous file exports

Exports use one durable lifecycle shared by feature-specific generators:

1. WebAPI validates the request and current identity, then commits `exports.ExportRequests` and a
   `GenerateExportCommand` in one transaction. A requester-scoped idempotency key uniquely identifies the logical
   request; the same key and parameters return it, while a different payload is rejected.
2. Jobs dispatches the existing outbox through RabbitMQ.
3. Consumer claims the request with an `xmin` concurrency token plus an expiring, UUIDv7 processing token.
4. A registered generator reads deterministic keyset batches and writes to a temporary file-backed stream.
5. Consumer uploads an attempt-specific key to the configured private storage provider, persists the provider key
   and completion metadata, and queues the generic notification in the same transaction.
6. The owner redeems the application link through authenticated status/download endpoints; only then is a short
   private GET URL created.

## Adding an export type

Add a stable `ExportType` value, a typed persisted parameter contract, and one explicit `IExportGenerator`
registration in Consumer. The generator owns feature filtering, batching, output formatting and record count.
It must not load the full dataset or file into memory. Reuse the common request, storage, notification, download,
retention and recovery paths.

## Recovery and consistency

Duplicate commands return without regenerating completed/failed/expired requests. Concurrent workers are fenced
by EF optimistic concurrency and the processing token; attempt-specific object keys prevent a stale worker from
overwriting another attempt. Retryable failures release the request to `Pending` and rethrow. Jobs requeues stale
leases from persisted state and deletes expired private objects. Uploads that cannot be associated with a commit
are deleted best-effort; configure an R2 lifecycle rule for the application `exports/` prefix as a final safeguard.

Administrative audit exports use a request-time upper watermark and descending `(OccurredAtUtc, Id)` keyset.
The watermark bounds concurrent new inserts but is not a strict snapshot, particularly for late commits and
backdated rows. No database transaction is held during generation or upload.

## Configuration and deployment

`Exports` configures `RetentionDays`, `PresignedDownloadExpiryMinutes`, `GenerationBatchSize`,
`ProcessingLeaseMinutes` and `CleanupIntervalMinutes`. Batch size controls resources, never total records.
`MaximumTemporaryFileSizeBytes` is a host capacity guard (10 GiB by default), not a record limit; exceeding it
records a terminal `resource_limit_exceeded` outcome instead of truncating the file.
Deploy the migration first, then Consumer (command and notification support), Jobs, WebAPI, and finally the admin
portal redemption route. The private R2 bucket must have public development URLs/custom domains disabled and the
runtime identities need private put/get/delete permissions. Ensure temporary disk can hold the largest export.

## Frontend and design-system handoff

The admin portal must replace the synchronous audit GET with the JSON `POST`, show that processing was accepted,
and add authenticated `/exports/{exportId}` redemption before `ExportReady` email delivery is enabled in a rollout.
That page should restore the intended URL after sign-in, query export status, call the download endpoint when
completed, and present expired, failed, forbidden and unavailable states. Regenerate the frontend API client after
the backend OpenAPI changes. The shared design system should review the generic `ExportReady` email; do not create
an audit-specific variant.

Known limitation: the current storage abstraction uses a single-request streaming PUT. It keeps memory bounded but
does not yet perform multipart upload; deployments must size request timeouts and temporary disk accordingly.
