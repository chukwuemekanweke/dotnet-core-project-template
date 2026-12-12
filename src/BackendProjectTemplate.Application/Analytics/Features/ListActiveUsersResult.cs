using BackendProjectTemplate.Domain.Analytics.ReadModels;

namespace BackendProjectTemplate.Application.Analytics.Features;

/// <summary>A page of active users and the cursor for the next page, or null on the last page.</summary>
public sealed record ListActiveUsersResult(IReadOnlyList<ActiveUserListItem> Items, string? NextCursor);
