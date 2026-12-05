namespace BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;

public sealed record ListAdminTenantsRequest(
    string? Search = null,
    string? Cursor = null,
    int Limit = 20);
