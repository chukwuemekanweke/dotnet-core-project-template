namespace BackendProjectTemplate.Domain.Stakeholders.ReadModels;

/// <summary>
/// Keyset page request ordered by <c>(Name, Id)</c>. <paramref name="Search"/> is a trimmed, non-empty
/// case-insensitive name fragment or <c>null</c>; the cursor fields are both set or both <c>null</c>.
/// </summary>
public sealed record TenantDirectoryRequest(
    string? Search,
    string? CursorName,
    Guid? CursorTenantId,
    int Limit);
