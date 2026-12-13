namespace BackendProjectTemplate.Domain.Analytics.ReadModels;

/// <summary>One keyset page of registrations, newest first. <see cref="HasMore"/> is true when a further page exists.</summary>
public sealed record RegisteredUserListPage(IReadOnlyList<RegisteredUserListItem> Items, bool HasMore);
