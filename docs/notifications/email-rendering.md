# Transactional email rendering

Production email is rendered and delivered only by the backend consumer. Templates are organised in template sets, one per tenant brand, with a fixed `default` set that every tenant falls back to. Brand text (product name, support address and so on) comes from one application-level `Brand` configuration.

```
Consumer/EmailTemplates/TemplateSets/
  default/en/BaseTemplate.html
  default/en/NotificationTypes/*.html
  default/fr/BaseTemplate.html
  default/fr/NotificationTypes/*.html
  {brandKey}/{language}/...   (optional, per tenant)
```

The dispatcher looks up the tenant (falling back to the platform tenant, `Guid.Empty`) and uses its `BrandKey` as the set name. Each file is read from the tenant's set when present and otherwise from `default`, so a tenant set only needs the files it overrides; adding a tenant-specific look means adding a `TemplateSets/{brandKey}` directory. `default` is a code constant (`EmailNotificationsOptions.DefaultTemplateSet`), not configuration. A brand key that is not a plain directory name is ignored in favour of `default`.

The templates are copied to the build and publish output (`EmailTemplates/**`), and so into the Consumer container image.

## Configuration

`Notifications:Email` requires sender details and supports:

- `UserPortalBaseUrl` and `AdminPortalBaseUrl`: absolute HTTPS origins/base paths without credentials, query or fragment.
- `AllowLoopbackHttpPortalUrls`: Development only. Permits `http://localhost`-style portal bases for local frontends; startup fails if it is enabled in any other environment.
- `Brand`: `ProductName`, a one-to-three-character `BrandMarkText`, and optional `SupportEmail` (a plain address), `OrganizationName`, `PostalAddress` and `PrivacyUrl` (HTTPS, no credentials).
- `TemplateSetsRootPath` (default `EmailTemplates/TemplateSets`), `BaseTemplateFileName` and `NotificationTemplatesFolder`.
- Mailtrap credentials supplied through the established runtime secret mechanism.

All URLs are validated once, at startup. `EmailPortalLinkResolver` builds the backend-owned values from that validated configuration: the brand text, the support `mailto:` link (`SupportEmailUrl`) and the portal action URLs. Every backend key is always present, with an empty value when an optional setting is not configured, so a notification payload can never supply or override one (for example, a payload cannot introduce `PrivacyUrl` or `SupportEmail`).

`Authentication:EmailConfirmationReminders:Schedule` (Consumer) lists offsets from sign-up at which an unconfirmed user gets a reminder with a fresh code, for example `["1.00:00:00", "3.00:00:00"]`. Offsets must increase and be at most 30 days. It is empty by default, so no reminders are sent until a schedule is approved.

| Key | Portal | Path |
| --- | --- | --- |
| `DashboardUrl` | user | `/dashboard` |
| `BillingUrl`, `BillingPortalUrl`, `ChoosePlanUrl`, `ResubscribeUrl`, `PayNowUrl` | user | `/billing` |
| `ActiveSessionsUrl` | user | `/security?tab=sessions` |
| `SecuritySettingsUrl` | user | `/security` |
| `SecureAccountUrl`, `ResetPasswordUrl` | user | `/forgot-password` |
| `ContinueSetupUrl` | user | `/confirm-email` |
| `VerificationUrl` | user | `/verification` |
| `AdminPortalUrl` | admin | `/` |
| `ExportDownloadUrl` | admin | `/exports/{exportId}` |

A route is added here only when the frontend page exists. A CTA whose route does not exist is omitted from the template instead of linking to a placeholder.

`ExportDownloadUrl` is derived from a validated export id in an `ExportReady` command. The durable payload never
contains a presigned R2 URL. Immediately before delivery, the dispatcher reloads the export and suppresses the
email if it is unavailable or expired, permission was revoked, the account was locked/deleted, or the verified
recipient address changed. The link therefore remains application-owned and requires an authenticated download.

## Template syntax

- `{{:Key:}}` inserts a value. In HTML it is always HTML-encoded; in the subject and preheader it is plain text and rendering fails if the result contains CR or LF.
- `{{:url:Key:}}` inserts a backend-owned URL (HTML-encoded). It resolves only from the trusted values above, never from the payload, and cannot be used in the subject or preheader.
- `{{?Key}}...{{/Key}}` includes a block only when the value is present and nonblank.
- `{{^Key}}...{{/Key}}` includes a block only when the value is missing or blank (for example a greeting without a name). Blocks do not nest.
- `{{:BodyHtml:}}` appears exactly once in each base template. The rendered notification body is inserted there and is not evaluated again.

Blocks are resolved against the template, then every placeholder is replaced in a single pass, so payload text that looks like a token is rendered literally. Every placeholder in a rendered section is required. A missing value, a malformed or unsupported token (such as `{{:raw:Key:}}`) and a mismatched block are configuration failures, logged at critical severity without payload values. A malformed token inside a block that is not rendered is not detected (see limitations).

Text placeholders are used only in element content, the `<title>` and the trusted `lang` attribute. Links use `{{:url:Key:}}` inside a quoted `href`. Templates contain no script, and no placeholder appears inside `<style>`. The catalog unit tests enforce this.

## Language and formatting

French requests (`fr` and `fr-*`) try French first and then English. Other language values render English. The delivery log records the language actually rendered. Producers pass typed payload records which map to the existing serialized dictionary contract. Dates are absolute UTC values formatted for en-GB or fr-FR; money includes an ISO currency code and explicit precision.

Messages are sent as HTML only.

## Delivery outcomes and telemetry

| Outcome | Log | Telemetry event | Message redelivered |
| --- | --- | --- | --- |
| Sent | `DeliveryStatus = Sent`, provider message ID | `EmailNotificationSent` | n/a |
| Suppressed | `DeliveryStatus = Suppressed`, `SuppressionReason`, `SuppressedAtUtc` | `EmailNotificationSuppressed` (`suppression_reason`) | No |
| Configuration failure | `FailureCategory = Configuration` | `EmailNotificationFailed` (`failure_category`) + critical log | No (dead-lettered) |
| Permanent provider rejection | `FailureCategory = Transport`, safe status-only reason | `EmailNotificationFailed` | No (dead-lettered) |
| Transient transport failure | `FailureCategory = Transport` | `EmailNotificationFailed` | Yes, after transport retries are exhausted |
| Delivered / bounced / rejected | Mailtrap webhook updates | existing webhook events | n/a |

Telemetry labels are limited to message ID, notification type, failure category and suppression reason. Recipients, payload values and OTPs are never labels. The `Transactional Email` Grafana alert fires on any configuration failure, and the email delivery dashboard shows failures by category and suppressions by reason.

A suppressed message is terminal: redelivery of the same message ID is skipped and later provider webhooks do not change it.

### Transient and permanent Mailtrap failures

The transport retries (up to three times, exponential backoff with jitter) only:

- connection failures (`HttpRequestException`) and `HttpClient` timeouts;
- Mailtrap SDK `HttpRequestFailedException` with HTTP 408, 429 or 5xx.

If those retries are exhausted, the exception reaches the RabbitMQ consumer unchanged and the message is requeued.

Any other SDK `HttpRequestFailedException` status (400, 401, 403, 404, 422, …) and SDK `RequestValidationException` are permanent: no retry. The transport throws `EmailDeliveryRejectedException` with a status-only message (provider details can echo recipients), and `SendNotificationHandler` maps it, like `NotificationConfigurationException`, to `CannotProcessMessageNonTransientException`, which the consumer rejects without requeue (dead letter).

Caller or shutdown cancellation is not retried and is not recorded as a failure; the message is redelivered later.

## Privacy and OTP operations

Notification logs store deterministic truncated hashes for recipients and mask every payload value. Subjects, preheaders, action URLs, application logs and configuration error logs must never contain OTPs or raw PII. A catalog test asserts the OTP appears only in the body of the three OTP templates.

OTP producers set `SendNotificationCommand.DeliverBeforeUtc` to the code's expiry. The deadline is checked:

1. when the command is processed;
2. again after the template is resolved and rendered, just before the first transport attempt;
3. by the transport before every retry attempt, using the same `TimeProvider`.

When the deadline has passed, nothing more is sent: the log is marked `Suppressed` with reason `Expired`, saved, `EmailNotificationSuppressed` is emitted, and the message completes without another attempt. Expiry is never retried. An attempt already in flight is not cancelled; if Mailtrap accepts it the send is recorded even if the deadline passes meanwhile. Acceptance by the provider does not guarantee the email reaches the inbox before expiry. Commands without the field (including older in-flight messages) are delivered as before; deadlines are never parsed from the localized payload.

The command payload still carries OTP plaintext through outbox, broker, possible DLQ and inbox storage so the consumer can render it. Its security therefore depends on existing database/broker access controls and backup policy. Do not add per-process encryption without a shared cross-host key-ring, rotation and recovery design. Expired OTPs remain invalid at authentication regardless.

## Known limitations

- If Mailtrap accepts a message and saving the `Sent` state then fails, redelivery can send a duplicate email. There is no provider idempotency key or reconciliation. Tracked in https://trello.com/c/fwkBsiRt.
- Template structure is validated only for the sections that render. A malformed placeholder inside a block that is not rendered is not detected until that block renders. Tracked in https://trello.com/c/pvkZdeo0.

[Documentation index](../../README.md#documentation)
