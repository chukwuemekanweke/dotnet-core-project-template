namespace BackendProjectTemplate.Domain.Authentication.Administration;

/// <summary>
/// Filters plus the keyset position to continue after: the <c>(CreatedAtUtc, UserId)</c> of the last user already
/// returned, or nulls for the first page.
/// </summary>
public sealed record AdminUserListRequest(
    string? Search,
    string? Role,
    bool? IsLocked,
    Guid? TenantId,
    DateTimeOffset? CursorCreatedAtUtc,
    Guid? CursorUserId,
    int Limit);
