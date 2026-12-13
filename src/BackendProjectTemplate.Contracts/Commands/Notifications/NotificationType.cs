namespace BackendProjectTemplate.Contracts.Commands.Notifications;

public enum NotificationType
{
    AccountCreated = 1,
    EmailConfirmationOtp = 2,
    ResetPasswordOtp = 3,
    PasswordResetSuccessful = 4,
    EmailConfirmationFollowUp = 5,
    SignInSuccessful = 6,
    AccountLocked = 7,
    TrialExpired = 8,
    SubscriptionCancelled = 9,
    SubscriptionInvoice = 10,
    SubscriptionRenewalReminder = 11,

    // Values are persisted as integers and travel through RabbitMQ as names: never renumber or rename.
    // Deploy the Consumer before any producer that emits a newly added value.
    SecuritySettingChanged = 12,
    KycVerified = 13,
    KycRejected = 14,
    AdminRoleChanged = 15,
    SubscriptionActivated = 16,
    SubscriptionAllocated = 17,
    UpcomingRenewal = 18,
    PaymentFailed = 19,
    WalletTopUpSucceeded = 20,
    ExportReady = 21
}
