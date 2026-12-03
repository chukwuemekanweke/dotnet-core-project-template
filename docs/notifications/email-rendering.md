# Transactional email rendering

Production email is rendered and delivered only by the backend consumer. Templates live under `EmailTemplates/TemplateSets/{brand}/{language}` and may fall back to the configured default brand.

## Configuration

`Notifications:Email` requires sender details and supports:

- `UserPortalBaseUrl` and `AdminPortalBaseUrl`: absolute HTTPS origins/base paths without query or fragment.
- `AllowLoopbackHttpPortalUrls`: Development only. Permits `http://localhost`-style portal bases for local frontends; startup fails if it is enabled in any other environment.
- `DefaultBrandKey` and `Brands`: product name, one-to-three-character text mark and optional support email, organization, postal address and HTTPS privacy URL.
- Mailtrap credentials supplied through the established runtime secret mechanism.

Portal actions use backend-owned fixed routes. A notification payload cannot supply or override an action URL.

| Key | Portal | Path |
| --- | --- | --- |
| `DashboardUrl` | user | `/dashboard` |
| `BillingUrl`, `BillingPortalUrl`, `ChoosePlanUrl`, `ResubscribeUrl`, `PayNowUrl` | user | `/billing` |
| `ActiveSessionsUrl`, `SecureAccountUrl`, `SecuritySettingsUrl` | user | `/security` |
| `ContinueSetupUrl` | user | `/confirm-email` |
| `AdminPortalUrl` | admin | `/` |

A route is added here only when the frontend page exists. A CTA whose route does not exist is omitted from the template instead of linking to a placeholder.

## Template syntax

- `{{:Key:}}` or `{{:text:Key:}}` inserts HTML-encoded text.
- `{{:url:Key:}}` inserts only an exact backend-allowlisted HTTPS URL.
- `{{:mailto:Key:}}` validates an email address and emits a mailto URL.
- `{{?Key}}...{{/Key}}` includes a block only when the value is present and nonblank.
- `{{^Key}}...{{/Key}}` includes a block only when the value is missing or blank (for example a greeting without a name). Blocks do not nest.
- Placeholder syntax is validated on the template only; payload values that look like tokens are rendered as encoded text. `Preheader` is optional in the base template.
- `{{:raw:BodyHtml:}}` is reserved for the base template. Raw payload HTML is rejected.

Every non-optional placeholder is required. Missing or malformed placeholders are configuration failures and are logged at critical severity without logging payload values.

## Language and formatting

French requests (`fr` and `fr-*`) try French first and then English. Other language values render English. Producers pass typed payload records which map to the existing serialized dictionary contract. Dates are absolute UTC values formatted for en-GB or fr-FR; money includes an ISO currency code and explicit precision.

Each message includes HTML and plaintext bodies. The delivery log records the actual rendered language, the resolved brand key, a SHA-256 hash of the subject/preheader/body/base template inputs, and a configuration/transport/unexpected failure category.

## Delivery outcomes and telemetry

| Outcome | Log | Telemetry event | Retried |
| --- | --- | --- | --- |
| Sent | `DeliveryStatus = Sent`, provider message ID | `EmailNotificationSent` | n/a |
| Suppressed | `DeliveryStatus = Suppressed`, `SuppressionReason`, `SuppressedAtUtc` | `EmailNotificationSuppressed` (`suppression_reason`) | No |
| Configuration failure | `FailureCategory = Configuration` | `EmailNotificationFailed` (`failure_category`) + critical log | No |
| Transport failure | `FailureCategory = Transport` | `EmailNotificationFailed` | Yes, by the broker for transient errors |
| Delivered / bounced / rejected | Mailtrap webhook updates | existing webhook events | n/a |

Telemetry labels are limited to message ID, notification type, failure category and suppression reason. Recipients, payload values and OTPs are never labels. The `Transactional Email` Grafana alert fires on any configuration failure, and the email delivery dashboard shows failures by category and suppressions by reason.

A suppressed message is terminal: redelivery of the same message ID is skipped and later provider webhooks do not change it.

## Privacy and OTP operations

Notification logs store deterministic truncated hashes for recipients and mask every payload value. Subjects, application logs and configuration error logs must never contain OTPs or raw PII.

OTP producers set `SendNotificationCommand.DeliverBeforeUtc` to the code's expiry. If the Consumer processes the command at or after that instant (a broker backlog or redelivery), the email is suppressed with reason `Expired` instead of being sent. Older messages without the field are delivered as before.

The command payload still carries OTP plaintext through outbox, broker, possible DLQ and inbox storage so the consumer can render it. Its security therefore depends on existing database/broker access controls and backup policy. Do not add per-process encryption without a shared cross-host key-ring, rotation and recovery design. Expired OTPs remain invalid at authentication regardless.

Mailtrap retries only connection failures, timeouts, HTTP 408, 429 and 5xx responses. Permanent provider 4xx and template/configuration failures are not transport retries. Message redelivery remains protected by the inbox and notification message ID.
