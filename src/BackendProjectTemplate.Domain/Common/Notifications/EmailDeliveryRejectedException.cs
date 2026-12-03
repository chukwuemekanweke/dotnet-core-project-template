namespace BackendProjectTemplate.Domain.Common.Notifications;

/// <summary>
/// The email provider permanently rejected a request (for example HTTP 400, 401, 403, 404 or 422).
/// Retrying the same message cannot succeed, so it must not be redelivered. The message is safe to log.
/// </summary>
public sealed class EmailDeliveryRejectedException(string message) : Exception(message);
