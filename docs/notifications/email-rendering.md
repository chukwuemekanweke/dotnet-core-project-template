# Transactional email rendering

Production email is rendered and delivered only by the backend consumer. Templates live under `EmailTemplates/TemplateSets/{brand}/{language}` and may fall back to the configured default brand.

## Configuration

`Notifications:Email` requires sender details and supports:

- `UserPortalBaseUrl` and `AdminPortalBaseUrl`: absolute HTTPS origins/base paths without query or fragment.
- `DefaultBrandKey` and `Brands`: product name, one-to-three-character text mark and optional support email, organization, postal address and HTTPS privacy URL.
- Mailtrap credentials supplied through the established runtime secret mechanism.

Portal actions use backend-owned fixed routes. A notification payload cannot supply or override an action URL.

## Template syntax

- `{{:Key:}}` or `{{:text:Key:}}` inserts HTML-encoded text.
- `{{:url:Key:}}` inserts only an exact backend-allowlisted HTTPS URL.
- `{{:mailto:Key:}}` validates an email address and emits a mailto URL.
- `{{?Key}}...{{/Key}}` includes a block only when the value is present and nonblank.
- Placeholder syntax is validated on the template only; payload values that look like tokens are rendered as encoded text. `Preheader` is optional in the base template.
- `{{:raw:BodyHtml:}}` is reserved for the base template. Raw payload HTML is rejected.

Every non-optional placeholder is required. Missing or malformed placeholders are configuration failures and are logged at critical severity without logging payload values.

## Language and formatting

French requests (`fr` and `fr-*`) try French first and then English. Other language values render English. Producers pass typed payload records which map to the existing serialized dictionary contract. Dates are absolute UTC values formatted for en-GB or fr-FR; money includes an ISO currency code and explicit precision.

Each message includes HTML and plaintext bodies. The delivery log records the actual rendered language, a SHA-256 hash of the subject/preheader/body/base template inputs, and a configuration/transport/unexpected failure category.

## Privacy and OTP operations

Notification logs store deterministic truncated hashes for recipients and mask every payload value. Subjects, application logs and configuration error logs must never contain OTPs or raw PII.

The command payload still carries OTP plaintext through outbox, broker, possible DLQ and inbox storage so the consumer can render it. Its security therefore depends on existing database/broker access controls and backup policy. Do not add per-process encryption without a shared cross-host key-ring, rotation and recovery design. Expired OTPs remain invalid at authentication even if a delayed email arrives; operators should treat repeated delayed OTP delivery as an incident signal.

Mailtrap retries only connection failures, timeouts, HTTP 408, 429 and 5xx responses. Permanent provider 4xx and template/configuration failures are not transport retries. Message redelivery remains protected by the inbox and notification message ID.
