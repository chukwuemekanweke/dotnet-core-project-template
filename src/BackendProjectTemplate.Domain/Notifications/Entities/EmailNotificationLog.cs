using BackendProjectTemplate.Contracts;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Domain.Notifications.Entities;

public sealed class EmailNotificationLog : Entity, IAggregateRoot
{
    private const int MaxFailureReasonLength = 4000;

    private EmailNotificationLog()
    {
    }

    private EmailNotificationLog(
        Guid messageId,
        Guid tenantId,
        Guid countryId,
        NotificationType notificationType,
        string language,
        Dictionary<string, string> notificationContent,
        string to,
        string? cc,
        string? bcc,
        DateTimeOffset enqueuedAtUtc)
    {
        MessageId = MessageIdValidator.EnsureVersion7(messageId);
        TenantId = tenantId;
        CountryId = countryId;
        NotificationType = notificationType;
        Language = language.Trim().ToLowerInvariant();
        NotificationContent = new Dictionary<string, string>(notificationContent);
        To = to.Trim();
        Cc = string.IsNullOrWhiteSpace(cc) ? null : cc.Trim();
        Bcc = string.IsNullOrWhiteSpace(bcc) ? null : bcc.Trim();
        EnqueuedAtUtc = enqueuedAtUtc;
        DeliveryStatus = EmailDeliveryStatus.Pending;
    }

    public Guid MessageId { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid CountryId { get; private set; }
    public NotificationType NotificationType { get; private set; }
    public string Language { get; private set; } = SupportedLanguages.Default;
    public Dictionary<string, string> NotificationContent { get; private set; } = [];
    public string To { get; private set; } = string.Empty;
    public string? Cc { get; private set; }
    public string? Bcc { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public DateTimeOffset EnqueuedAtUtc { get; private set; }
    public DateTimeOffset? SentAtUtc { get; private set; }
    public DateTimeOffset? DeliveredAtUtc { get; private set; }
    public string? FailureReason { get; private set; }
    public EmailNotificationFailureCategory? FailureCategory { get; private set; }
    public EmailNotificationSuppressionReason? SuppressionReason { get; private set; }
    public DateTimeOffset? SuppressedAtUtc { get; private set; }
    public EmailDeliveryStatus DeliveryStatus { get; private set; }
    public DateTimeOffset? FailedAtUtc { get; private set; }
    public string? DeliveryFailureReason { get; private set; }
    public DateTimeOffset? LastDeliveryEventAtUtc { get; private set; }

    public static EmailNotificationLog Create(
        Guid messageId,
        Guid tenantId,
        Guid countryId,
        NotificationType notificationType,
        Dictionary<string, string> notificationContent,
        string to,
        string? cc,
        string? bcc,
        DateTimeOffset enqueuedAtUtc)
        =>
        new(
            messageId,
            tenantId,
            countryId,
            notificationType,
            SupportedLanguages.Default,
            notificationContent,
            to,
            cc,
            bcc,
            enqueuedAtUtc);

    public static EmailNotificationLog Create(
        Guid messageId,
        Guid tenantId,
        Guid countryId,
        NotificationType notificationType,
        string language,
        Dictionary<string, string> notificationContent,
        string to,
        string? cc,
        string? bcc,
        DateTimeOffset enqueuedAtUtc) =>
        new(messageId, tenantId, countryId, notificationType, language, notificationContent, to, cc, bcc, enqueuedAtUtc);

    /// <summary>Records the language actually rendered, which differs from the request after an English fallback.</summary>
    public void SetRenderedLanguage(string language) => Language = SupportedLanguages.Normalize(language);

    public void MarkSent(string providerMessageId, DateTimeOffset utcNow)
    {
        if (IsTerminal)
        {
            return;
        }

        ProviderMessageId = NormalizeProviderMessageId(providerMessageId);
        SentAtUtc = utcNow;
        FailureReason = null;
        FailureCategory = null;
        DeliveryStatus = EmailDeliveryStatus.Sent;
    }

    public void MarkSuppressed(EmailNotificationSuppressionReason reason, DateTimeOffset utcNow)
    {
        if (IsTerminal || SentAtUtc is not null)
        {
            return;
        }

        DeliveryStatus = EmailDeliveryStatus.Suppressed;
        SuppressionReason = reason;
        SuppressedAtUtc = utcNow;
        FailureReason = null;
        FailureCategory = null;
    }

    public void MarkFailed(EmailNotificationFailureCategory category, string reason)
    {
        SentAtUtc = null;
        FailureCategory = category;
        FailureReason = NormalizeFailureReason(reason);
    }

    public void MarkDelivered(DateTimeOffset deliveredAtUtc)
    {
        if (IsTerminal)
        {
            return;
        }

        DeliveryStatus = EmailDeliveryStatus.Delivered;
        DeliveredAtUtc = deliveredAtUtc;
        LastDeliveryEventAtUtc = deliveredAtUtc;
        FailedAtUtc = null;
        DeliveryFailureReason = null;
    }

    public void MarkBounced(DateTimeOffset failedAtUtc, string? reason) =>
        MarkDeliveryFailed(EmailDeliveryStatus.Bounced, failedAtUtc, reason);

    public void MarkRejected(DateTimeOffset failedAtUtc, string? reason) =>
        MarkDeliveryFailed(EmailDeliveryStatus.Rejected, failedAtUtc, reason);

    public bool IsSuppressed => DeliveryStatus == EmailDeliveryStatus.Suppressed;

    private bool IsTerminal => DeliveryStatus is
        EmailDeliveryStatus.Delivered or EmailDeliveryStatus.Bounced or EmailDeliveryStatus.Rejected or EmailDeliveryStatus.Suppressed;

    private void MarkDeliveryFailed(EmailDeliveryStatus status, DateTimeOffset failedAtUtc, string? reason)
    {
        if (IsTerminal)
        {
            return;
        }

        DeliveryStatus = status;
        FailedAtUtc = failedAtUtc;
        DeliveryFailureReason = NormalizeFailureReason(reason ?? string.Empty);
        LastDeliveryEventAtUtc = failedAtUtc;
    }

    private static string NormalizeFailureReason(string reason)
    {
        var normalized = string.IsNullOrWhiteSpace(reason)
            ? "Unknown email delivery failure."
            : reason.Trim();

        return normalized.Length <= MaxFailureReasonLength
            ? normalized
            : normalized[..MaxFailureReasonLength];
    }

    private static string NormalizeProviderMessageId(string providerMessageId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerMessageId);

        return providerMessageId.Trim();
    }
}
