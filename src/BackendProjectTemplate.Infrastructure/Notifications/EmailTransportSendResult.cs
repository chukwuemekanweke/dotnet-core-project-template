namespace BackendProjectTemplate.Infrastructure.Notifications;

/// <summary>
/// The provider message ID when the provider accepted the message, or null when the delivery deadline passed
/// before an attempt was made and nothing was sent.
/// </summary>
internal sealed record EmailTransportSendResult(string? ProviderMessageId)
{
    public static EmailTransportSendResult DeadlinePassed { get; } = new((string?)null);
}
