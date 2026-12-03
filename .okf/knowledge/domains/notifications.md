---
type: domain
title: Notifications Domain
description: Email notifications sent via the Consumer, Mailtrap delivery webhook processing, and email templates
resource: okf://knowledge/domains/notifications
tags:
    - context
    - domain
    - notifications
    - email
governance: context
code_refs:
    - src/BackendProjectTemplate.Application/Notifications/**
    - src/BackendProjectTemplate.Domain/Notifications/**
    - src/BackendProjectTemplate.Infrastructure/Notifications/**
    - src/BackendProjectTemplate.WebAPI/Features/EmailNotifications/**
    - src/BackendProjectTemplate.Consumer/Notifications/**
    - src/BackendProjectTemplate.Consumer/EmailTemplates/**
    - src/BackendProjectTemplate.Consumer/Authentication/**
    - src/BackendProjectTemplate.Consumer/Subscriptions/SendSubscriptionRenewalReminderHandler.cs
    - src/BackendProjectTemplate.Contracts/Commands/Notifications/**
    - src/BackendProjectTemplate.DatabaseMigrator/Scripts/PostDeploy/0001.template-seeder.postdeploy.sql
    - tests/unit/BackendProjectTemplate.Consumer.UnitTests/Notifications/**
    - tests/integration/BackendProjectTemplate.WebAPI.IntegrationTests/EmailNotifications/**
sources:
    - kind: file
      path: src/BackendProjectTemplate.Domain/Notifications/Entities/EmailNotificationLog.cs
generated:
    at: "2026-09-23T00:00:00Z"
    by: human
status: stable
---
## Scope

- `SendNotificationCommand` (`Contracts`) carries `NotificationContent` for a given `NotificationMedium`/`NotificationType` (email, SMS, app push, web push are modeled as content types even where only
  email is currently wired up end to end).
- The actual send happens in `Consumer` using `EmailTemplates/TemplateSets` (a `default` template set), driven by an `EmailNotificationTemplate`/`EmailNotificationLog` record for tracking.
- Templates are registry-backed in English and French. French requests fall back to English; other
  languages normalize to English. The seed must remain idempotent and contain one row per persisted
  `NotificationType`/language pair without renumbering the enum.
- `EmailTemplateRenderer` owns rendering. Text values are HTML-encoded; URL and mailto placeholders
  are explicit; action URLs come only from configured HTTPS portal bases and the fixed backend route
  allowlist. Only the base template may use trusted raw `BodyHtml`. Missing/malformed placeholders,
  unsafe URLs and subject CR/LF are configuration failures.
  Malformed-token checks run against the template, never the rendered output, so token-like text
  in a payload value is encoded rather than failing delivery. The preheader block is optional.
  `{{?Key}}`/`{{^Key}}` blocks render when a value is present/absent; blocks do not nest.
- Tenant brand keys select template sets and configured brand metadata with default-brand fallback.
  Templates must not introduce remote placeholder assets, fake legal addresses, empty links or an
  unsubscribe link before an optional-notification policy exists.
- `NotificationType` integers are persisted and its names travel through RabbitMQ (`JsonStringEnumConverter`):
  never rename or renumber a value. New values are allocated up front in the enum and must be
  deployed to the Consumer before any producer emits them.
- `SendNotificationCommand.DeliverBeforeUtc` (optional) marks a delivery deadline such as an OTP
  expiry; the dispatcher suppresses rather than sends late messages. Suppression is a terminal
  `EmailDeliveryStatus.Suppressed` with an `EmailNotificationSuppressionReason`, is never retried and
  emits `EmailNotificationSuppressed`. Failures emit `EmailNotificationFailed` with the failure category.
- Portal bases must be HTTPS. `AllowLoopbackHttpPortalUrls` permits loopback http only when the
  Consumer runs in Development.
- Every transport message contains HTML and plaintext. The send log records the rendered language, resolved brand key,
  SHA-256 template version and failure category. Recipient addresses are hashed and all payload
  values are masked in this log; raw OTP/PII must not appear in subjects or application logs.
- Producer-specific payload records map typed values to the existing command dictionary to preserve
  serialized message compatibility. Dates are absolute UTC and localized for en/fr; money includes
  an ISO code and explicit precision.
- Mailtrap retries only connection failures, timeouts, HTTP 408/429 and 5xx. Permanent provider 4xx
  and rendering/configuration failures are nontransient. Message-level redelivery remains guarded by
  the inbox and notification message ID.
- Delivery status comes back via the Mailtrap delivery webhook (`ProcessMailtrapDeliveryWebhook` in Application, received at `WebAPI/Features/EmailNotifications/Webhooks`), recorded as an
  `EmailDeliveryWebhookInbox` entry and published as `EmailDeliveryWebhookReceived` (`Contracts.Events`) through the outbox for downstream handling in `Consumer` — see [[async-processing]].

Follows the standard [[vertical-slices]] feature-folder shape and the [[unit-testing]]/[[integration-testing]] conventions.

## OTP payload boundary

OTP values still cross the transactional outbox, broker, possible dead-letter path and inbox in the
serialized command because the Consumer needs them to render the email. Do not add per-process
encryption: a compatible design requires a shared cross-host key ring, rotation and recovery policy.
Expired codes remain invalid at authentication. Retention/DLQ cleanup is an operational policy
decision and must not delete generic messaging records without an approved scope.
