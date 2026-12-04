namespace BackendProjectTemplate.Infrastructure.Notifications;

/// <summary>
/// Backend-owned template values. Every key is always present, with an empty value when the optional setting
/// is not configured, so a payload can never supply or override one of these keys.
/// </summary>
internal sealed record EmailTrustedValues(
    IReadOnlyDictionary<string, string> Text,
    IReadOnlyDictionary<string, string> Urls);
