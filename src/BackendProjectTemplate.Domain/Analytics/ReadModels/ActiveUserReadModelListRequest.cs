namespace BackendProjectTemplate.Domain.Analytics.ReadModels;

/// <summary>
/// The day and tenant to list, plus the keyset position to continue after: the <c>(LastActivityAtUtc, StakeholderId)</c>
/// of the last user already returned, or nulls for the first page.
/// </summary>
public sealed record ActiveUserReadModelListRequest(
    DateOnly Date,
    Guid? TenantId,
    DateTimeOffset? CursorLastActivityAtUtc,
    Guid? CursorStakeholderId,
    int Limit);
