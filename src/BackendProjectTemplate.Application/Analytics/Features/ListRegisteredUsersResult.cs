using BackendProjectTemplate.Domain.Analytics.ReadModels;

namespace BackendProjectTemplate.Application.Analytics.Features;

/// <summary>A page of registrations and the cursor for the next page, or null on the last page.</summary>
public sealed record ListRegisteredUsersResult(IReadOnlyList<RegisteredUserListItem> Items, string? NextCursor);
