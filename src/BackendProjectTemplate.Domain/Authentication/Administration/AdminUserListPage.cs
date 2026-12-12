namespace BackendProjectTemplate.Domain.Authentication.Administration;

/// <summary>One keyset page of users, newest first. <see cref="HasMore"/> is true when a further page exists.</summary>
public sealed record AdminUserListPage(IReadOnlyList<AdminUserListItem> Items, bool HasMore);
