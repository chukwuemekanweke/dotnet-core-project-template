---
type: infrastructure
title: File Upload and Object Storage Architecture (Cloudflare R2)
description: IObjectStorageService/IObjectStorageProvider abstraction over Cloudflare R2, presigned upload flow, and the avatar/file-upload feature shape
resource: okf://knowledge/infrastructure/file-storage
tags:
    - constraint
    - infrastructure
    - storage
    - file-upload
    - cloudflare-r2
governance: constraint
code_refs:
    - src/BackendProjectTemplate.Infrastructure/Storage/**
    - src/BackendProjectTemplate.Domain/Common/Storage/**
    - src/BackendProjectTemplate.Domain/Common/FileUploads/**
    - src/BackendProjectTemplate.Application/Common/FileUploads/**
    - src/BackendProjectTemplate.Application/Stakeholders/AvatarUploads/**
    - src/BackendProjectTemplate.Contracts/Commands/Storage/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Infrastructure/Storage/CloudflareR2ObjectStorageProvider.cs
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Shape

- Application/Domain depend on `IObjectStorageService`/`IObjectStorageProvider` (Domain-defined), never on Cloudflare R2 SDK types directly. `CloudflareR2ObjectStorageProvider` (built via
  `ICloudflareR2ClientFactory`) is the real implementation; `NoopObjectStorageProvider` is used where object storage is not configured (e.g. some test/dev paths).
- Runtime provider selection is data-driven through the active `FileStorage` row in `infrastructure.Providers`. The Cloudflare implementation and seed data use the exact key
  `cloudflare_r2`; the template seed activates it and deactivates `noop`. Docker Compose forwards the seven `CLOUDFLARE_R2_*` launcher variables into the corresponding
  `ObjectStorage__CloudflareR2__*` .NET configuration keys for WebAPI, Consumer, and Jobs.
- `PublicBaseUrl` is required. URLs returned for objects uploaded or promoted to the public bucket are always built from this public development/custom-domain base URL, never from the
  private S3 API endpoint and bucket name.
- Uploads use a presigned-URL flow: the client requests a presigned upload (`ObjectStoragePresignedUploadRequest`/`Result`), uploads directly to R2, then the app promotes the object from a
  quarantine/staging visibility to its final visibility (`ObjectStoragePromotionRequest`, `ObjectStorageVisibility`) once validated. This is the pattern the `AvatarUploads` and `Common/FileUploads`
  features implement — a `FileUploadSession` entity tracks the lifecycle.
- Rejected/orphaned uploads are cleaned up asynchronously via `Contracts.Commands.Storage.DeleteQuarantinedObject`, dispatched through the outbox (see [[transactional-outbox]]), not deleted synchronously in the request path.
- Private generated exports use `UploadPrivateAsync` and persist both the logical object key and provider key.
  `CreatePrivatePresignedDownloadAsync` signs a short-lived GET against that provider's private bucket with a
  safe attachment filename. Application emails contain an authenticated application route, never this bearer URL.

## Constraint

New file-upload features reuse `IObjectStorageService` and the existing presign → upload → promote lifecycle rather than inventing a new upload mechanism per feature.
Generated exports are not client uploads: they use the same provider abstraction but are streamed from Consumer
to the private bucket and retrieved only after owner authorization.
