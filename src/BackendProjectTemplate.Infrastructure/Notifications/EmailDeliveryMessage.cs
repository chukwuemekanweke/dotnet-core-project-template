namespace BackendProjectTemplate.Infrastructure.Notifications;

/// <param name="DeliverBeforeUtc">Optional deadline; the transport checks it before every send attempt.</param>
internal sealed record EmailDeliveryMessage(
    string FromAddress,
    string FromName,
    string To,
    string Subject,
    string HtmlBody,
    string[]? Cc,
    string[]? Bcc,
    DateTimeOffset? DeliverBeforeUtc = null);
