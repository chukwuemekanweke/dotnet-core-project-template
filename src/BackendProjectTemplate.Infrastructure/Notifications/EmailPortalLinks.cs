namespace BackendProjectTemplate.Infrastructure.Notifications;

internal sealed record EmailPortalLinks(
    IReadOnlyDictionary<string, string> Values,
    IReadOnlySet<string> AllowedUrls);
