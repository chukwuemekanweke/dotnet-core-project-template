using BackendProjectTemplate.Domain.Auditing.ReadModels;

namespace BackendProjectTemplate.Application.Auditing.Features.ListAdministrativeAudits;

/// <summary>A page of audit records, newest first, and the cursor for the next page, or null on the last page.</summary>
public sealed record ListAdministrativeAuditsResult(IReadOnlyList<AdministrativeAuditListItem> Items, string? NextCursor);
