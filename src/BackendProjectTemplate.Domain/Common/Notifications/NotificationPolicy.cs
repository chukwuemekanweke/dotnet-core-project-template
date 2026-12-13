using BackendProjectTemplate.Contracts.Commands.Notifications;

namespace BackendProjectTemplate.Domain.Common.Notifications;

/// <summary>
/// Server-owned delivery policy per notification type. Producers and callers cannot override it.
/// Only renewal reminders are optional (controlled by the stakeholder's billing-reminder preference).
/// Every other billing notice (activation, cancellation, trial end, payment failure, wallet credit,
/// invoices and receipts) stays mandatory until product and legal confirm it may be suppressed.
/// </summary>
public static class NotificationPolicy
{
    private static readonly IReadOnlyDictionary<NotificationType, (NotificationCategory Category, bool IsOptional)> Policies =
        new Dictionary<NotificationType, (NotificationCategory, bool)>
        {
            [NotificationType.AccountCreated] = (NotificationCategory.Account, false),
            [NotificationType.EmailConfirmationOtp] = (NotificationCategory.Authentication, false),
            [NotificationType.ResetPasswordOtp] = (NotificationCategory.Authentication, false),
            [NotificationType.PasswordResetSuccessful] = (NotificationCategory.Security, false),
            [NotificationType.EmailConfirmationFollowUp] = (NotificationCategory.Account, false),
            [NotificationType.SignInSuccessful] = (NotificationCategory.Security, false),
            [NotificationType.AccountLocked] = (NotificationCategory.Security, false),
            [NotificationType.TrialExpired] = (NotificationCategory.Subscriptions, false),
            [NotificationType.SubscriptionCancelled] = (NotificationCategory.Subscriptions, false),
            [NotificationType.SubscriptionInvoice] = (NotificationCategory.Invoices, false),
            [NotificationType.SubscriptionRenewalReminder] = (NotificationCategory.Subscriptions, true),
            [NotificationType.SecuritySettingChanged] = (NotificationCategory.Security, false),
            [NotificationType.KycVerified] = (NotificationCategory.Kyc, false),
            [NotificationType.KycRejected] = (NotificationCategory.Kyc, false),
            [NotificationType.AdminRoleChanged] = (NotificationCategory.Security, false),
            [NotificationType.SubscriptionActivated] = (NotificationCategory.Subscriptions, false),
            [NotificationType.SubscriptionAllocated] = (NotificationCategory.Subscriptions, false),
            [NotificationType.UpcomingRenewal] = (NotificationCategory.Subscriptions, true),
            [NotificationType.PaymentFailed] = (NotificationCategory.Payments, false),
            [NotificationType.WalletTopUpSucceeded] = (NotificationCategory.Wallet, false),
            [NotificationType.ExportReady] = (NotificationCategory.Account, false)
        };

    public static NotificationCategory GetCategory(NotificationType notificationType) =>
        Resolve(notificationType).Category;

    /// <summary>True when the stakeholder's billing-reminder preference may suppress this type.</summary>
    public static bool IsOptional(NotificationType notificationType) =>
        Resolve(notificationType).IsOptional;

    // Unknown types are mandatory: a missing classification must never silently drop an email.
    private static (NotificationCategory Category, bool IsOptional) Resolve(NotificationType notificationType) =>
        Policies.TryGetValue(notificationType, out var policy) ? policy : (NotificationCategory.Account, false);

    public static bool IsClassified(NotificationType notificationType) => Policies.ContainsKey(notificationType);
}
