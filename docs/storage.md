# Cloudflare R2 avatar uploads

Avatar files are uploaded by the browser directly to the private R2 bucket through a 10-minute presigned `PUT`. The API validates the quarantined object and conditionally copies the exact validated ETag into the public bucket before updating the stakeholder profile.

Configure `ObjectStorage:CloudflareR2` with the R2 S3 API endpoint, public and private bucket names, credentials, an application folder, and the public CDN/custom-domain base URL. `PublicBaseUrl` is used only for completed public objects; presigned uploads always use the S3 API endpoint.

The private bucket also needs environment-specific CORS configuration. Allow `PUT` from each frontend origin, allow the `Content-Type` request header, and optionally expose `ETag`. Do not use a wildcard production origin unless that access is intentional.

Configure an R2 lifecycle rule that deletes objects under this prefix after a short retention period:

```text
{ApplicationFolder}/quarantine/avatars/
```

After completion, the API records a `DeleteQuarantinedObject` command in the outbox with the upload state change. The Consumer handles that reusable command and deletes the private object through the configured storage provider. The lifecycle rule remains the fallback for abandoned uploads or commands that exhaust their retries. Keep the private bucket non-public; only validated copies belong in the configured public bucket.

The presigned upload workflow is implemented by `FileUploadService`. Feature modules provide an `IFileUploadPolicy` that defines their size limit, allowed content types and extensions, signature validation, expiry, object-key layout, and whether the validated object is promoted to public or private storage. All modules persist the common lifecycle in `FileUploadSessions`, scoped by tenant, owner type, owner ID, purpose, and policy key. Each module supplies a server-controlled owner-type string, such as `stakeholder` or `contract`, so IDs from different aggregate types cannot be confused. `InitiatedByStakeholderId` separately records the actor that started the upload when one exists and remains nullable for system-initiated uploads. A module creates its own association record only when the completed file has additional domain meaning, such as a KYC document or contract attachment referencing the shared session. Avatars need no association table because completion updates the stakeholder profile directly. `AvatarUploadPolicy` is the profile-avatar implementation; document modules can provide their own policy without duplicating session columns, storage validation, or promotion logic.

See [asynchronous exports](architecture/asynchronous-exports.md) for private file delivery and download authorization.

[Documentation index](../README.md#documentation)
