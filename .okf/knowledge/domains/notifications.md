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
    - src/BackendProjectTemplate.Domain/Common/Notifications/**
    - src/BackendProjectTemplate.Infrastructure/Notifications/**
    - src/BackendProjectTemplate.WebAPI/Features/EmailNotifications/**
    - src/BackendProjectTemplate.Consumer/Notifications/**
    - src/BackendProjectTemplate.Consumer/EmailTemplates/**
    - src/BackendProjectTemplate.Consumer/Authentication/**
    - src/BackendProjectTemplate.Consumer/Subscriptions/SendSubscriptionRenewalReminderHandler.cs
    - src/BackendProjectTemplate.Consumer/Subscriptions/SendSubscriptionNotificationHandler.cs
    - src/BackendProjectTemplate.Consumer/Subscriptions/SendUpcomingRenewalNoticeHandler.cs
    - src/BackendProjectTemplate.Consumer/Subscriptions/UpcomingRenewalNoticeOptions.cs
    - src/BackendProjectTemplate.Consumer/Payments/CreditWalletHandler.cs
    - src/BackendProjectTemplate.Consumer/Payments/UnsuccessfulPaymentConcludedHandler.cs
    - src/BackendProjectTemplate.Contracts/Commands/Notifications/**
    - src/BackendProjectTemplate.Domain/Common/Notifications/**
    - src/BackendProjectTemplate.Domain/Common/Formatting/**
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
- The actual send happens in `Consumer` using tenant template sets under `EmailTemplates/TemplateSets/{set}/{en|fr}/`
  (`BaseTemplate.html`, `NotificationTypes/*.html`; copied to build/publish output), driven by an
  `EmailNotificationTemplate`/`EmailNotificationLog` record for tracking. The set is the tenant's `BrandKey`
  (platform tenant `Guid.Empty` as fallback); each file falls back individually to the fixed `default` set
  (`EmailNotificationsOptions.DefaultTemplateSet` — a constant, never configuration). Only `TemplateSetsRootPath`
  is configurable. Brand text stays app-level (`Notifications:Email:Brand`).
- Templates are registry-backed in English and French. French requests fall back to English; other
  languages normalize to English. The seed must remain idempotent and contain one row per persisted
  `NotificationType`/language pair without renumbering the enum.
- `EmailTemplateRenderer` owns rendering and supports only: `{{:Key:}}` (HTML-encoded in HTML; plain
  text with CR/LF rejection in subject/preheader), `{{:url:Key:}}` (trusted backend URLs only),
  non-nesting `{{?Key}}`/`{{^Key}}` blocks, and the base template's single `{{:BodyHtml:}}` marker.
  The rendered body is inserted only at that marker and never re-evaluated; blocks are resolved on the
  template and placeholders replaced in one pass, so token-like payload values stay literal. There is
  no raw HTML, mailto or text placeholder kind. Missing values and malformed tokens in rendered sections
  are configuration failures. Do not add loops, helpers, expressions or a template engine.
- `EmailPortalLinkResolver` builds all backend-owned values (brand text, `SupportEmailUrl` mailto, portal
  routes) from `Notifications:Email`, validated once at startup. Every trusted key is always present
  (empty when unconfigured) and overrides payload keys, so a payload cannot add `PrivacyUrl` etc.
- Branding is one application-level `Notifications:Email:Brand` shared by all tenants; the dispatcher
  does not read tenants. Templates must not introduce remote placeholder assets, fake legal addresses,
  empty links or an unsubscribe link before an optional-notification policy exists.
- `NotificationType` integers are persisted and its names travel through RabbitMQ (`JsonStringEnumConverter`):
  never rename or renumber a value. New values are allocated up front in the enum and must be
  deployed to the Consumer before any producer emits them.
- `SendNotificationCommand.DeliverBeforeUtc` (optional) marks a delivery deadline such as an OTP
  expiry. It is checked on receipt, after rendering, and by the transport before every retry attempt
  (via `EmailDeliveryMessage.DeliverBeforeUtc` and the injected `TimeProvider`); a passed deadline
  suppresses rather than sends. An in-flight attempt the provider accepts is recorded as sent. Suppression is a terminal
  `EmailDeliveryStatus.Suppressed` with an `EmailNotificationSuppressionReason`, is never retried and
  emits `EmailNotificationSuppressed`. Failures emit `EmailNotificationFailed` with the failure category.
- Portal bases must be HTTPS. `AllowLoopbackHttpPortalUrls` permits loopback http only when the
  Consumer runs in Development.
- Messages are HTML only. The send log records the rendered language and failure category. Recipient
  addresses are hashed and all payload values are masked in this log; raw OTP/PII must not appear in
  subjects, preheaders, URLs or application logs (asserted by the catalog test).
- Producer-specific payload records map typed values to the existing command dictionary to preserve
  serialized message compatibility. Dates are absolute UTC and localized for en/fr; money includes
  an ISO code and explicit precision.
- Mailtrap (SDK `HttpRequestFailedException.StatusCode`) retries only connection failures, `HttpClient`
  timeouts, HTTP 408/429 and 5xx; exhausted transient failures propagate and RabbitMQ requeues. Other
  statuses and `RequestValidationException` become `EmailDeliveryRejectedException` (status-only
  message), which `SendNotificationHandler` maps with `NotificationConfigurationException` to
  `CannotProcessMessageNonTransientException` (dead letter). Caller cancellation is neither retried nor
  recorded as a failure. Message-level redelivery remains guarded by the inbox and notification message ID.
- Accepted limitations: a provider-accepted send whose `Sent` save fails can duplicate on redelivery
  (https://trello.com/c/fwkBsiRt); malformed tokens inside unrendered blocks go undetected
  (https://trello.com/c/pvkZdeo0). Do not add ledgers, idempotency machinery or a template parser for these.
- Delivery status comes back via the Mailtrap delivery webhook (`ProcessMailtrapDeliveryWebhook` in Application, received at `WebAPI/Features/EmailNotifications/Webhooks`), recorded as an
  `EmailDeliveryWebhookInbox` entry and published as `EmailDeliveryWebhookReceived` (`Contracts.Events`) through the outbox for downstream handling in `Consumer` — see [[async-processing]].

Follows the standard [[vertical-slices]] feature-folder shape and the [[unit-testing]]/[[integration-testing]] conventions.

## Authentication notification producers

All producers build commands through `Consumer/Notifications/NotificationCommandFactory`, which takes
recipient, tenant and language from the stakeholder read model. When a source message is given, the
notification `MessageId` is `NotificationMessageId.Derive(sourceMessageId, type, discriminator)`, so
reprocessing the same source yields the same notification ID (business-level idempotency on top of
the inbox). The derived ID must be a UUIDv7 — the RabbitMQ `Sender` rejects any other version — so
`Derive` keeps the source's v7 timestamp prefix and fills the rest from a SHA-256 hash.

- AccountCreated: on `UserEmailConfirmed`; for sign-ups that confirm the email up front (Google),
  from `UserCreatedHandler` instead, because those never publish `UserEmailConfirmed`.
- EmailConfirmationFollowUp: `UserCreatedHandler` schedules `SendEmailConfirmationReminderCommand`
  through the outbox at `Authentication:EmailConfirmationReminders:Schedule` offsets (empty by default,
  so nothing is sent until product approves a schedule). The handler re-checks the user and sends a
  fresh code only while the email is unconfirmed.
- PasswordResetSuccessful: `CompletePasswordResetHandler` publishes `UserPasswordResetCompleted` in the
  same transaction as the reset; the Consumer sends the notice. Password-reset OTP lifetime stays 2 minutes.
- SignInSuccessful: every sign-in. Payload carries `SignInMethod` (`UserSignInMethods`), a parsed
  device description and a masked IP (`IpAddressMasker`); never the raw IP or user agent.
- SecuritySettingChanged: on the six `UserSecurityActivityTypes`; copy is server-owned per type.
- Location is omitted: IP location is enriched asynchronously and is usually unavailable at send time.

KYC: `StakeholderKycVerified`/`StakeholderKycRejected` produce KycVerified/KycRejected, with the
notification ID derived from the verification attempt and a tenant check against the stakeholder. The
rejected email shows no reason (none is available) and links to `/verification`, since retry is always allowed.

Admin roles: `AdminUserMutationExecutor` writes `AdminRoleChanged` to the outbox inside the role mutation's
transaction, only when the assignment or removal actually committed (`Unchanged` and failures write nothing).
The event sets `StakeholderId` to the target's stakeholder explicitly, because `EventPublisher` otherwise fills
in the acting user. The Consumer checks the stakeholder belongs to `TargetUserId` before emailing, names the
actor from their profile (fallback "An administrator") and omits the design's permission list (no
customer-facing permission descriptions exist).

## Subscription notification producers

Financial-document resend reuses the mandatory `SubscriptionInvoice` template as a generic payment-document notice.
Customer invoice/receipt resend endpoints require a UUID `Idempotency-Key`, derive a stable notification message ID from
the document/type/key, and enqueue through the outbox. The recipient email and country come from the immutable document
party snapshot and reference data; request payloads cannot choose a recipient or URL. `FinancialDocumentUrl` is a
trusted value assembled by `EmailPortalLinkResolver` from the configured user portal base, an allow-listed document
type and document ID. Concurrent and repeated requests return accepted when the deterministic message ID
already exists. The outbox unique index arbitrates insertion. The guarantee lasts for the lifetime of the
outbox row. The application has no scheduled outbox deletion. Operational purges shorten this guarantee.
Missing, malformed and all-zero keys return 400 `financial_document_resend_idempotency_key_invalid`.
Unavailable snapshot recipients return 422 `financial_document_resend_recipient_unavailable`.
Delivery remains audited by
the normal email notification log.

Subscription producers never build emails themselves. Inside the same transaction as the state change they
write `SendSubscriptionNotificationCommand(SubscriptionId, Kind)` (`SubscriptionNotificationKinds`):
`activated` (first paid activation only; renewals are receipts, BE-NOTIF-07), `allocated` (immediate
allocation or scheduled activation, never at scheduling time), `cancellation_scheduled` (customer or admin),
`cancelled` (immediate, only if the subscription had been Active) and `trial_expired` (expiry of a `Trial`
allocation). `SendSubscriptionNotificationHandler` re-reads the subscription and stays silent if the state no
longer matches the kind. The recipient is the stakeholder owning the billing account in the subscription's
tenant; tenant-owned billing accounts get no email. The notification ID is derived from (subscription, type,
kind), so each kind is sent once per subscription. These handlers read through the write-side `IRepository`
because the read connection may lag the commit that produced the command.

`UpcomingRenewal` is scheduled by `ActivateSubscriptionHandler` (paid activation and each fulfilled renewal) at
`periodEnd - Subscriptions:UpcomingRenewalNotice:LeadTime`. The lead time defaults to 3 days (code default and
Consumer `appsettings.json`, the only host that reads it); a deployment may override it, and an empty/null value
disables the notice. It is scheduled only when the whole lead time still lies ahead: a period no longer than the
lead time (or a renewal fulfilled that late) gets no notice rather than an immediate or backdated one. Existing
subscriptions are not backfilled; do not add a migration or job for that. On delivery it requires an
Active, auto-renewing, non-cancelling subscription with the same period end and a usable recurring
authorization, quotes the ending period's price (what the renewal charges) and sets `DeliverBeforeUtc` to
the renewal time.

`SubscriptionRenewalReminder` is a different notice, not a duplicate: `RenewSubscriptionHandler` schedules it at
renewal time + `Subscriptions:Renewal:ReminderSchedule` offsets, and it is sent only while the renewal remains
unfulfilled ("payment needs attention"), deduplicated by reminder sequence on the renewal. `UpcomingRenewal` is
strictly before the renewal time, the reminder after it; keep both. Stored prices are actual currency amounts: `CurrencyPrecision.TryFormat` formats them unscaled and an
unknown currency or unsupported precision means no email rather than a guessed amount. Copy omits claims with no backend
source (trial data retention, the allocating administrator, a feedback link).

## Payment and wallet notification producers

`PaymentFailed` is sent by `UnsuccessfulPaymentConcludedHandler` only for `PaymentStatus.Failed` (subscription
purchase or wallet top-up); expired checkouts, cancellations and uncredited underpayments send nothing.
`UnsuccessfulPaymentNotification` therefore publishes for wallet top-ups only when they Failed (subscription
payments still publish on any unsuccessful outcome to release the Pending subscription). Renewal charge failures
use the renewal reminder instead. `PaymentTransaction.FailureReason` is raw provider text, not a normalized
classification: it is never shown and no reason is inferred from it. The copy is generic, server-owned and
localized in the template ("We could not complete your … Please try again."), and makes no claim about whether
the customer was charged. Add a status-to-wording mapping only if another outcome ever triggers this email.

`WalletTopUpSucceeded` is written by `CreditWalletHandler` in the credit's transaction, keyed to the payment
transaction. It deliberately omits the wallet balance (the `WalletUrl` link shows the authoritative balance) and
any receipt (receipts are `ReceiptIssued`, BE-NOTIF-07); do not add balance snapshots or placeholder receipt
links. Both quote amounts through `CurrencyPrecision.TryFormat` (stored amounts are actual currency amounts) and go to the payer only
if they belong to the payment's tenant. Both carry `PaymentProvider`, the `PaymentProvider.ProviderName` of the
payment's `PaymentProviderId` (a platform-level record, read only after the payment matched the tenant/payer);
an unresolved provider sends an empty value and the template omits the row. `WalletUrl` points at the dashboard,
where the wallet lives.

## Delivery policy and preferences

`ExportReady` is one mandatory generic notification for all export types. Its durable content contains the safe
export id and display metadata, never an object key or presigned URL. `EmailPortalLinkResolver` derives a trusted
`/exports/{id}` URL from persisted context: User Portal for customer financial PDFs, Admin Portal for administrative
financial PDFs and audit exports. Before transport, the dispatcher reloads the completed, unexpired request and
revalidates current permission, account state, verified email and recipient equality; failures are terminally
suppressed. A notification retry never regenerates the export.

`Domain/Common/Notifications/NotificationPolicy` is the server-owned category and optional/mandatory map
for every `NotificationType`; producers and API callers cannot override it, and unclassified values are
mandatory. Only renewal reminders (`SubscriptionRenewalReminder`, `UpcomingRenewal`) are optional, governed
by `Stakeholder.BillingReminderEmailsEnabled` (default true). Other billing notices stay mandatory until
product/legal approve suppression; widen the map rather than adding producer-side checks.

The dispatcher reads the preference at delivery time (after the expiry check, before rendering) and records
an opt-out as terminal `Suppressed` with `EmailNotificationSuppressionReason.OptedOut`, never retried. A
preference applies only when the stakeholder belongs to the command's tenant. Only optional notices get
`EmailPreferencesUrl` (`/preferences`) in the footer. Signed unsubscribe links and `List-Unsubscribe`
headers are deliberately absent: Data Protection keys are not persisted or shared across hosts.

The preferences API (`GET/PUT .../me/preferences`) exposes `billingReminderEmails`; on PUT it is optional
and omission leaves the stored value unchanged, so clients that only send theme/language cannot reset it.

## OTP payload boundary

OTP values still cross the transactional outbox, broker, possible dead-letter path and inbox in the
serialized command because the Consumer needs them to render the email. Do not add per-process
encryption: a compatible design requires a shared cross-host key ring, rotation and recovery policy.
Expired codes remain invalid at authentication. Retention/DLQ cleanup is an operational policy
decision and must not delete generic messaging records without an approved scope.
