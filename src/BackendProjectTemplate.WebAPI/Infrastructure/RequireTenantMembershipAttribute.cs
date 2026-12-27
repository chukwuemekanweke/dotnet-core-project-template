namespace BackendProjectTemplate.WebAPI.Infrastructure;

/// <summary>
/// Marks authenticated customer endpoints whose X-Tenant-Id must match the tenant of the authenticated stakeholder.
/// Platform administration endpoints intentionally do not use this marker because they authorize cross-tenant scope
/// through explicit administrative permissions.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireTenantMembershipAttribute : Attribute;
