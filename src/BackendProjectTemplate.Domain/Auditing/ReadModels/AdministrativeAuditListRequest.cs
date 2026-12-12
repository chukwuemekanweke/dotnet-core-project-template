namespace BackendProjectTemplate.Domain.Auditing.ReadModels;

/// <summary>
/// Filter plus the keyset position to continue after: the <c>(OccurredAtUtc, Id)</c> of the last record already
/// returned, or nulls for the first page.
/// </summary>
public sealed record AdministrativeAuditListRequest(
    AdministrativeAuditFilter Filter,
    DateTimeOffset? CursorOccurredAtUtc,
    Guid? CursorId,
    int Limit);
