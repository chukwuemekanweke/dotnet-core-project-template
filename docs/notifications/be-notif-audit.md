# BE-NOTIF audit and delivery plan

This audit compares the eight Trello tickets with the backend source at `5fa57c2`, the pinned frontend handoff and 22-template catalog, and the live email templates in Project Template Design System. Source code, rather than the investigation commit notes, was treated as authoritative.

## Dependency and gap matrix

| Ticket | Baseline before this work | Principal gap | Dependency / decision | Planned PR |
| --- | --- | --- | --- | --- |
| BE-NOTIF-01 | Partial: dispatcher, Mailtrap transport/webhook, outbox/inbox, logs, 11 enum values, en/fr files and five producers existed | Unsafe string substitution, no URL policy/plaintext/fallback/version/failure category, type 11 not seeded, incomplete privacy controls and old layout | No ticket dependency. OTP payload protection needs an approved shared-key and retention design | Foundation PR first |
| BE-NOTIF-02 | Partial: confirmation/reset/sign-in/lock producers; registry types 1–7 | Missing committed account-created/reset-success/security-change events and guarded follow-up schedule; payloads need enrichment | Keep current two-minute OTP lifetime until the owner changes policy; BE-AUTH-01 remains deferred | Separate PR after foundation |
| BE-NOTIF-03 | Partial: renewal reminder producer and subscription transition machinery | Missing lifecycle event mapping, stale-command guards and preference classification | Blocked on BE-NOTIF-08 semantics; renewal lead time and trial-retention copy require policy | After BE-NOTIF-08 decisions |
| BE-NOTIF-04 | Partial: payment outcome and committed wallet-credit flows exist | No eligible payment-failure/wallet-success notification events or authoritative balance contract | BE-WALLET-01 is still TODO; receipt links also require BE-DOC-02/03 | Blocked/partial only after wallet dependency |
| BE-NOTIF-05 | Partial: KYC verified event and callback idempotency exist | No rejected transition event/email or safe reason mapping | No dependency beyond foundation; reapply eligibility must follow existing KYC policy | Separate PR |
| BE-NOTIF-06 | Partial: role mutation, audit and MFA exist | No committed role-change outbox event/email | No dependency beyond foundation | Separate PR |
| BE-NOTIF-07 | Missing: no invoice/receipt domain or authoritative issued-document event | Cannot truthfully render invoice/receipt state or owner-scoped link | Blocked on BE-DOC-01/02/03; attachments additionally need BE-DOC-04 | Blocked; do not fabricate documents |
| BE-NOTIF-08 | Partial: stakeholder language/theme preferences exist | Missing server-owned categories, suppression outcome, preference audit and safe unsubscribe contract | Product/legal decision required for optional billing categories and mandatory receipts/notices | Separate PR before BE-NOTIF-03 |

## Existing infrastructure audit

- `NotificationType` values 1–11 are persisted and serialized; their numeric values must not change.
- `SendNotificationCommand` is produced through the transactional outbox, consumed through the inbox, and deduplicated again by `EmailNotificationLog.MessageId`.
- Mailtrap delivery webhooks update the existing delivery log. This remains the provider abstraction and the frontend remains transport-free.
- Existing producers covered confirmation OTP, reset OTP, successful sign-in, account lock and subscription renewal reminder.
- The pre-foundation renderer inserted dictionary values without contextual escaping and accepted raw HTML. The log stored recipient addresses and most payload values in plaintext.
- The database seed had en/fr rows for types 1–10 but omitted type 11 even though its files and producer existed.
- There is no financial-document aggregate. The existing `Invoice.html` file was only email copy and is not evidence that an invoice was issued or paid.

## BE-NOTIF-01 acceptance mapping

| Acceptance area | Implementation | Verification |
| --- | --- | --- |
| Reuse backend delivery pipeline | Existing dispatcher, handler, transport, outbox/inbox, log and webhook retained | Existing idempotency/redelivery/webhook tests plus solution test suite |
| Registry completeness | Idempotent post-deploy seed includes all 11 values in en/fr and preheaders | Fresh and repeated migrator integration assertions expect 22 rows and both type 11 rows |
| Shared responsive layout | Table-based 600 px layout, inline styles, MSO wrapper, mobile and dark-mode rules; no remote logo, fake address, empty link or unsubscribe | en/fr renderer tests; manual test-inbox matrix remains below |
| Tenant/default branding | Configured brand mark/name/support/legal fields with default fallback | Dispatcher tenant/default tests and option validation |
| Safe portal links | HTTPS user/admin bases and fixed backend route map; payload values cannot override routes | URL injection, allowlist and override tests |
| Context-aware rendering | Text is HTML encoded, URL/mailto/raw placeholders are explicit, raw HTML is limited to the already-rendered body | Name/HTML injection, unsafe URL, malformed/missing placeholder and optional-block tests |
| Subject safety | Subject supports text only and rejects CR/LF before transport; OTP subjects contain no code | CRLF test and seeded-subject inspection |
| Localized values | Typed payload records map existing commands to localized absolute date/money formatting | en/fr date and currency unit tests |
| Plaintext alternative | Transport message and Mailtrap request include derived plain text | renderer and Mailtrap request tests |
| Language fallback | `fr`/`fr-*` tries French then English; all other values use English | French render and missing-French fallback tests |
| Diagnostics | SHA-256 template version and failure category persisted; configuration failures are critical logs | delivery-log and configuration-failure tests |
| Privacy | Recipient addresses are hashed in the log and all payload values are default-deny masked | OTP/PII masking tests |
| Retry classification | Mailtrap retries timeouts, connection failures, 408, 429 and 5xx; permanent 4xx/configuration failures are not retried | transient/nontransient classification tests |
| Enum/message compatibility | Existing numeric enum values and command dictionary shape retained | numeric compatibility test and existing consumer tests |

## Open verification and blockers

- Outlook desktop/web, Gmail and Apple Mail rendering must be exercised through non-production test inboxes. Automated source tests verify the structural responsive/dark-mode rules but cannot certify proprietary client rendering.
- OTP values necessarily remain in plaintext in the transactional outbox message, RabbitMQ payload, dead-letter paths and backups until consumed/expired. Application logs and notification logs no longer retain them. Encrypting message fields requires a shared key-ring and rotation/recovery policy across the producing and consuming hosts; implementing local-only encryption would break delivery after restart or on another host.
- No retention job currently distinguishes expired OTP notification messages from other outbox/inbox records. A retention period, DLQ ownership and backup policy must be approved before destructive cleanup is introduced.
- OTP delivery may be retried after its validity window. The email renders the absolute expiry and existing authentication code rejects expired OTPs, but an expiry-aware broker discard contract is not present yet.
- BE-NOTIF-04 must not claim an authoritative wallet balance before BE-WALLET-01 supplies it. BE-NOTIF-07 must not create document numbers, links, paid status or attachments before BE-DOC-01/02/03 establish those facts.

## PR sequence

1. BE-NOTIF-01 foundation.
2. BE-NOTIF-02, BE-NOTIF-05, BE-NOTIF-06 and BE-NOTIF-08 as independent reviewable PRs.
3. BE-NOTIF-03 after preference semantics and renewal/trial policy decisions.
4. BE-NOTIF-04 after verifying the BE-WALLET-01 contract; document links remain omitted until BE-DOC-02/03.
5. BE-NOTIF-07 only after BE-DOC-01/02/03 provide authoritative issued-document events and authorized routes.

Trello cards remain in DOING until their code is merged and the relevant tests are verified.
