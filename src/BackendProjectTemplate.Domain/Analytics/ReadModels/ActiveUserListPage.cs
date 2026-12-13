namespace BackendProjectTemplate.Domain.Analytics.ReadModels;

/// <summary>One keyset page of active users, most recently active first. <see cref="HasMore"/> is true when a further page exists.</summary>
public sealed record ActiveUserListPage(IReadOnlyList<ActiveUserListItem> Items, bool HasMore);
