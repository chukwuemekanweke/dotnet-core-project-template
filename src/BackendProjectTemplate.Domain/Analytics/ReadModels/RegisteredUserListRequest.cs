namespace BackendProjectTemplate.Domain.Analytics.ReadModels;

/// <summary>
/// The half-open registration range and tenant, plus the keyset position to continue after: the
/// <c>(SignUpTimestamp, StakeholderId)</c> of the last registration already returned, or nulls for the first page.
/// </summary>
public sealed record RegisteredUserListRequest(
    DateTimeOffset FromUtc,
    DateTimeOffset ToExclusiveUtc,
    Guid? TenantId,
    DateTimeOffset? CursorCreatedAtUtc,
    Guid? CursorStakeholderId,
    int Limit);
