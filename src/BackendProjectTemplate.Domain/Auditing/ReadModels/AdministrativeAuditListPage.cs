namespace BackendProjectTemplate.Domain.Auditing.ReadModels;

/// <summary>One keyset page of audit records, newest first. <see cref="HasMore"/> is true when a further page exists.</summary>
public sealed record AdministrativeAuditListPage(IReadOnlyList<AdministrativeAuditListItem> Items, bool HasMore);
