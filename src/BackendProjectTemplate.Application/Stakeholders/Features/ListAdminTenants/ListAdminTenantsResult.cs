namespace BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;

public sealed record ListAdminTenantsResult(
    IReadOnlyList<AdminTenantResponse> Items,
    string? NextCursor);
