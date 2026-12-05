namespace BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;

public sealed record ListAdminTenantsCommand(string? Search, string? Cursor, int Limit);
