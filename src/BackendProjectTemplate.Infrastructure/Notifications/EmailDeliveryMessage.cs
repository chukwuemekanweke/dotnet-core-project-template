namespace BackendProjectTemplate.Infrastructure.Notifications;

internal sealed record EmailDeliveryMessage(
    string FromAddress,
    string FromName,
    string To,
    string Subject,
    string HtmlBody,
    string TextBody,
    string[]? Cc,
    string[]? Bcc);
