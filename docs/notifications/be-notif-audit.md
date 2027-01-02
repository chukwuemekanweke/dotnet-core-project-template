# BE-NOTIF audit, dependency matrix and delivery plan

Baseline: `main` at `5fa57c2`. Requirements come from the BE-NOTIF implementation brief, the frontend handoff/catalog pinned at `nextjs-project-template@0517fff` (the JSON catalog is authoritative for per-template content) and `Project-Template-Design-System` `email-pages/live/` (no relevant changes after `ad9386e`). Source code is authoritative for current runtime behaviour.

Baseline build/test before any BE-NOTIF change: format, build and all 12 test projects passed.

## Existing notification architecture (reused, not replaced)

| Concern | Existing component |
| --- | --- |
| Command | `SendNotificationCommand` + `EmailNotificationContent` (dictionary wire format) |
| Production | `ICommandSender.SendAsync` / `ScheduleSendAsync` → `OutboxWriter` (transactional outbox, `AvailableAtUtc` for delayed delivery) |
| Transport to Consumer | Jobs `OutboxMessageProcessor` → `RabbitMqOutboxMessageDispatcher` |
| Consumption | `BaseMessageHandler` (inbox dedup by message ID) → `SendNotificationHandler` → `EmailNotificationDispatcher` |
| Registry | `notifications.EmailNotificationTemplates` seeded by `0001.template-seeder.postdeploy.sql` |
| Templates | `Consumer/EmailTemplates/TemplateSets/{brand}/{language}` with per-file fallback to `default`; BE-NOTIF-01 keeps this layout, makes `default` a fixed constant (no `DefaultBrandKey` option) and adds a single app-level `Brand` config |
| Provider | `IEmailTransportProvider` / `MailtrapEmailTransportProvider` |
| Audit | `EmailNotificationLog`, Mailtrap delivery webhooks, Loki custom events, `email-delivery-overview` dashboard |

Serialization: the outbox stores enum integers; RabbitMQ (`DefaultRabbitSerializer`) sends enum **names**. Renaming a `NotificationType` member breaks in-flight messages; adding one requires the Consumer to be deployed before any producer emits it.

## NotificationType allocation

Allocated in BE-NOTIF-01 so ticket branches do not collide. Values 21–23 are reserved (not yet in the enum) for BE-NOTIF-07.

| Value | Name | Ticket | Template file |
| --- | --- | --- | --- |
| 1 | AccountCreated | 02 | AccountCreated.html |
| 2 | EmailConfirmationOtp | 02 | ConfirmEmail.html |
| 3 | ResetPasswordOtp | 02 | ResetPassword.html |
| 4 | PasswordResetSuccessful | 02 | PasswordResetSuccessful.html |
| 5 | EmailConfirmationFollowUp | 02 | EmailConfirmationFollowUp.html |
| 6 | SignInSuccessful | 02 | SignInSuccessful.html |
| 7 | AccountLocked | 02 | AccountLocked.html |
| 8 | TrialExpired | 03 | TrialExpired.html |
| 9 | SubscriptionCancelled | 03 | CancelledSubscription.html |
| 10 | SubscriptionInvoice | 07 | Invoice.html (name kept; see 07) |
| 11 | SubscriptionRenewalReminder | 01/03 | SubscriptionRenewalReminder.html |
| 12 | SecuritySettingChanged | 02 | SecuritySettingChanged.html |
| 13 | KycVerified | 05 | KycVerified.html |
| 14 | KycRejected | 05 | KycRejected.html |
| 15 | AdminRoleChanged | 06 | AdminRoleChanged.html |
| 16 | SubscriptionActivated | 03 | SubscriptionActivated.html |
| 17 | SubscriptionAllocated | 03 | SubscriptionAllocated.html |
| 18 | UpcomingRenewal | 03 | UpcomingRenewal.html |
| 19 | PaymentFailed | 04 | PaymentFailed.html |
| 20 | WalletTopUpSucceeded | 04 | WalletTopUpSucceeded.html |
| 21 (reserved) | InvoiceIssued | 07 | InvoiceIssued.html |
| 22 (reserved) | InvoiceOverdue | 07 | InvoiceOverdue.html |
| 23 (reserved) | SubscriptionReceipt | 07 | Invoice.html |

## 22-design coverage matrix (baseline)

| Design | Type | Producer at baseline | Gap |
| --- | --- | --- | --- |
| AccountCreated | 1 | none | trigger on `UserEmailConfirmed` (Consumer handler only logs today); Google sign-up confirms email without that event |
| ConfirmEmail | 2 | `EmailConfirmationOtpSender` | design alignment only |
| EmailConfirmationFollowUp | 5 | none | needs scheduled reminder + fresh OTP; schedule is a product decision |
| ResetPassword | 3 | `ResetPasswordHandler` | design alignment; keep 2-minute lifetime |
| PasswordResetSuccessful | 4 | none | `CompletePasswordResetHandler` publishes no event |
| SignInSuccessful | 6 | `UserSignInSuccessfulHandler` | raw IP/UA only; no method or location in the event |
| AccountLocked | 7 | `UserSignInFailedHandler` | `LockedUntilUtc` only; reset does not clear lockout |
| SecuritySettingChanged | 12 | none | `UserSecurityActivityOccurred` exists with six activity types; consumer stores activity only |
| KycVerified | 13 | none | `StakeholderKycVerified` outbox event exists with no consumer |
| KycRejected | 14 | none | Rejected transition publishes nothing; provider gives no reason data |
| AdminRoleChanged | 15 | none | role mutation commits audit but writes no outbox message |
| SubscriptionActivated | 16 | none | `ActivateSubscriptionHandler` emits telemetry only |
| SubscriptionAllocated | 17 | none | allocate / activate-allocated handlers emit telemetry only |
| CancelledSubscription | 9 | none | three cancellation handlers, none notify |
| TrialExpired | 8 | none | `ExpireSubscriptionHandler` knows allocation source |
| SubscriptionRenewalReminder | 11 | `SendSubscriptionRenewalReminderHandler` | fires after a failed/unauthorised renewal; payload only `PeriodEnd` |
| UpcomingRenewal | 18 | none | no pre-charge schedule or lead-time setting exists |
| PaymentFailed | 19 | none | `UnsuccessfulPaymentConcluded` (subscription intent only, no amount/reason) |
| WalletTopUpSucceeded | 20 | none | `CreditWalletHandler` is idempotent but publishes nothing; no balance snapshot |
| Invoice / SubscriptionReceipt | 10/23 | none | no invoice/receipt domain (BE-DOC-01/02/03) |
| InvoiceIssued | 21 | none | blocked on BE-DOC |
| InvoiceOverdue | 22 | none | blocked on BE-DOC |

## Ticket dependency and gap matrix

| Ticket | Baseline | Dependency | Status target for this work |
| --- | --- | --- | --- |
| BE-NOTIF-01 | Partial | none | Complete under the revised scope (PR #97) |
| BE-NOTIF-02 | Partial (4 of 8 producers) | 01 | Implemented pending review; follow-up reminders inactive until a schedule is configured |
| BE-NOTIF-05 | Event exists for verified only | 01 | Implemented pending review; rejection reason omitted (no provider data) |
| BE-NOTIF-06 | Missing | 01 | Implemented pending review; permission summary omitted |
| BE-NOTIF-08 | Missing | 01, product/legal policy | Complete under the revised scope (PR #101): classification, billing-reminder preference, dispatch-time enforcement |
| BE-NOTIF-03 | Missing | 01, 08 | Complete under the revised scope (PR #102 + completion): lifecycle triggers; UpcomingRenewal on by default, 3 days before renewal (`Subscriptions:UpcomingRenewalNotice:LeadTime`) |
| BE-NOTIF-04 | Missing | 01, 08 | Complete under the revised scope (PR #103 + completion): failure and committed-credit notices with provider name and generic failure copy; balance and receipt links excluded by scope |
| BE-NOTIF-07 | Missing | BE-DOC-01/02/03 (+04 for PDF) | Blocked by dependency; compatibility groundwork only |

## External dependencies

| Ticket | State in code | Effect |
| --- | --- | --- |
| BE-WALLET-01 | Wallet credit is idempotent per payment transaction; no top-up initiation idempotency, no tenant filter on wallet lookup, no balance-after snapshot | Not a blocker for NOTIF-04: the top-up email confirms the funded amount and links to the wallet instead of quoting a balance |
| BE-DOC-01/02/03 | No invoice/receipt entities, numbering, issuance events or read routes | NOTIF-07 blocked; not a blocker for NOTIF-04 (receipts belong to `ReceiptIssued`) |
| BE-DOC-04 | No PDF generation | Attachments out of scope |
| BE-AUTH-01 | Deferred | Not implemented |

## Security findings at baseline (addressed in BE-NOTIF-01)

- Payload values were inserted into HTML without contextual escaping; raw HTML was accepted.
- Notification logs stored recipient addresses and payload values (including OTPs) in plaintext.
- OTP commands could be delivered after the code expired (broker backlog/redelivery).
- Processed outbox rows retained OTP plaintext indefinitely.
- Type 11 had templates and a producer but no registry rows.

- Permanent Mailtrap rejections (4xx) were requeued by RabbitMQ; they are now dead-lettered, and only connection failures, timeouts, 408, 429 and 5xx are retried.
- Transport retries could send an OTP after its expiry; the deadline is now checked before every attempt.

Residual risk: OTPs remain in plaintext in the broker queue, any dead-letter queue and database backups taken before dispatch. Broker DLQ retention and backup policy are operational decisions outside this repository.

Accepted limitations (deferred):

- A send accepted by Mailtrap followed by a failed `Sent` save can produce a duplicate on redelivery: https://trello.com/c/fwkBsiRt.
- Malformed placeholders inside blocks that do not render are not detected: https://trello.com/c/pvkZdeo0.

## Shared-file coordination

Every ticket touches `NotificationType.cs` (allocation done in 01), the post-deploy seed, `EmailPortalLinkResolver`, the template catalog tests and the OKF notifications concept. PRs are therefore **stacked** and must merge in order:

`01 → 02 → 05 → 06 → 08 → 03 → 04 → 07`

Each PR targets the previous ticket's branch so its diff shows only that ticket; GitHub retargets it when the base merges. Migrations are generated on top of the previous branch, so there is one migration chain.

## Delivery policy matrix (BE-NOTIF-08)

Server-owned in `NotificationPolicy`. "Optional" means the stakeholder's billing-reminder preference can suppress it.
OD-20 (frontend handoff) allows opting out of all billing categories; the implementation brief limits that to
approved reminders until product/legal confirm, so the other billing rows are mandatory for now.

| Design | Type | Category | Delivery |
| --- | --- | --- | --- |
| AccountCreated | 1 | account | mandatory |
| ConfirmEmail | 2 | authentication | mandatory |
| ResetPassword | 3 | authentication | mandatory |
| PasswordResetSuccessful | 4 | security | mandatory |
| EmailConfirmationFollowUp | 5 | account | mandatory |
| SignInSuccessful | 6 | security | mandatory |
| AccountLocked | 7 | security | mandatory |
| TrialExpired | 8 | subscriptions | mandatory (pending policy) |
| CancelledSubscription | 9 | subscriptions | mandatory (pending policy) |
| Invoice / SubscriptionReceipt | 10 | invoices | mandatory (pending legal) |
| SubscriptionRenewalReminder | 11 | subscriptions | optional |
| SecuritySettingChanged | 12 | security | mandatory |
| KycVerified | 13 | kyc | mandatory |
| KycRejected | 14 | kyc | mandatory |
| AdminRoleChanged | 15 | security | mandatory |
| SubscriptionActivated | 16 | subscriptions | mandatory (pending policy) |
| SubscriptionAllocated | 17 | subscriptions | mandatory (pending policy) |
| UpcomingRenewal | 18 | subscriptions | optional |
| PaymentFailed | 19 | payments | mandatory (pending legal) |
| WalletTopUpSucceeded | 20 | wallet | mandatory (pending policy) |
| InvoiceIssued | 21 (reserved) | invoices | mandatory (pending legal) |
| InvoiceOverdue | 22 (reserved) | invoices | mandatory (pending legal) |

Frontend contract: `GET {stakeholders}/me/preferences` returns `{ theme, language, billingReminderEmails }`.
`PUT` accepts `{ theme, language, billingReminderEmails? }`; omit `billingReminderEmails` to keep the stored value.
There is no setting for mandatory notices.

## Policy decisions

| Decision | Ticket | Current behaviour | Safe implementation | Blocks |
| --- | --- | --- | --- | --- |
| Password-reset OTP lifetime | 02 | 2 minutes | keep 2 minutes; render actual expiry | nothing |
| Confirmation reminder schedule/count | 02 | none | configurable offsets, empty by default (no reminders sent) | activation |
| Sign-in notice on every sign-in vs new device | 02 | every sign-in | keep every sign-in | nothing |
| Upcoming renewal lead time | 03 | none | 3 days by default; per-deployment override; empty/null disables | nothing |
| Upcoming renewal for short periods | 03 | n/a | sent only when the whole lead time lies ahead of the renewal; otherwise skipped for that renewal (never late or backdated) | nothing |
| Backfill for existing subscriptions | 03 | n/a | none: notices are scheduled when a period is activated or renewed after deployment | nothing |
| Trial data retention | 03 | none in code | omit retention claims from copy | nothing |
| Activation email on renewal | 03 | n/a | first paid activation only; renewal confirmation belongs to receipts (07) | nothing (reviewable) |
| Expiry of non-trial subscriptions | 03 | n/a | no email (no design); period-end cancellations were already notified when scheduled | nothing (reviewable) |
| Feedback link on cancellation | 03 | no configured feedback URL | omitted | feedback action |
| Admin cancellation notice | 03 | n/a | notify on administrative cancellation too (customer-visible change) | nothing (reviewable) |
| Which billing notices may be suppressed | 08 | none | only approved reminder categories optional; receipts/invoices/payment failures mandatory until legal approves | broader opt-out |
| Signed unsubscribe link | 08 | none | omitted: Data Protection keys are not persisted/shared across hosts | unsubscribe link |
| KYC rejection reason mapping | 05 | provider gives no reason | omit reason; generic copy | nothing |
| Admin role change on removal | 06 | n/a | notify on assignment and removal | nothing |
| Overdue invoice frequency | 07 | n/a | not implemented | 07 |
| Wallet balance / receipt link | 04 | n/a | excluded by scope; the email links to the wallet for the balance, receipts are `ReceiptIssued` (07) | nothing |
| Which payment outcomes email | 04 | n/a | only `Failed`; expired/cancelled/underpaid send nothing | nothing |
| Provider name | 04 | n/a | `PaymentProvider.ProviderName` of the payment's provider; row omitted when unresolved | nothing |
| Failure reason | 04 | raw provider text | never shown; generic localized copy ("We could not complete your … Please try again."), no claim about charges | nothing |
| PDF attachments | 07 | n/a | out of scope | attachments |

## Approved scope revisions

These decisions are settled; do not reopen them in ticket work.

- BE-NOTIF-01: no plaintext bodies, template version/hash logging, extra OTP-at-rest encryption, per-tenant
  brand configuration (tenant template sets stay) or manual cross-client checks.
- BE-NOTIF-08: one billing-reminder preference; only `SubscriptionRenewalReminder` and `UpcomingRenewal` are
  optional. No signed unsubscribe tokens, unauthenticated unsubscribe endpoint, `List-Unsubscribe` header, shared
  signing keys, per-notification preferences or wider billing opt-outs.
- BE-NOTIF-03: no backfill of upcoming-renewal notices for subscriptions active before the change.
- BE-NOTIF-04: no wallet balance or receipt link in `WalletTopUpSucceeded`; no new payment-outcome triggers.

## Renewal notices: two types, two purposes

| | `UpcomingRenewal` (18) | `SubscriptionRenewalReminder` (11) |
| --- | --- | --- |
| Purpose | Heads-up before an automatic charge | Payment needs attention after automatic renewal could not complete |
| Scheduled by | `ActivateSubscriptionHandler` on paid activation and on each fulfilled renewal | `RenewSubscriptionHandler` at the renewal time |
| Sent at | `renewal time − LeadTime` (3 days) | `renewal time + ReminderSchedule` offsets (2 and 6 days) |
| Requires | Active, auto-renewing, not cancelling, same period end, usable recurring authorization | Renewal not fulfilled/cancelled, subscription still on the same period |
| Deadline | `DeliverBeforeUtc` = renewal time | none (grace period) |
| Deduplication | Notification ID from (subscription, renewal time) | Reminder sequence recorded on the renewal |

Their windows do not overlap (one strictly before the renewal time, the other after it at positive offsets), and a fulfilled
renewal suppresses outstanding reminders, so a customer gets at most one heads-up and, only when the charge could
not complete, the follow-up reminders.

Trello cards stay in DOING until their PRs are merged and tests verified.

[Documentation index](../../README.md#documentation)
