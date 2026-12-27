using BackendProjectTemplate.Domain.Common.Authorization;

namespace BackendProjectTemplate.Domain.UnitTests.Authorization;

public sealed class When_ResolvingRolePermissionMappings_Should
{
    [Fact]
    public void EnforceLeastPrivilegeAndCombineMultipleRoles()
    {
        var compliance = RolePermissionMappings.ForRole(ApplicationRoles.ComplianceOfficer);
        compliance.ShouldContain(ApplicationPermissions.Kyc.Manage);
        compliance.ShouldNotContain(ApplicationPermissions.Payments.Manage);

        var finance = RolePermissionMappings.ForRole(ApplicationRoles.FinanceOfficer);
        finance.ShouldContain(ApplicationPermissions.Payments.Manage);
        finance.ShouldContain(ApplicationPermissions.Payments.AnalyticsRead);
        finance.ShouldNotContain(ApplicationPermissions.Users.Manage);
        finance.ShouldContain(ApplicationPermissions.Subscriptions.Allocate);
        finance.ShouldNotContain(ApplicationPermissions.Subscriptions.ManagePlans);
        var administrator = RolePermissionMappings.ForRole(ApplicationRoles.Administrator);
        administrator.ShouldContain(ApplicationPermissions.Subscriptions.ManagePlans);
        administrator.ShouldContain(ApplicationPermissions.Users.AnalyticsRead);

        var support = RolePermissionMappings.ForRole(ApplicationRoles.SupportAgent);
        support.ShouldContain(ApplicationPermissions.Users.Read);
        support.ShouldNotContain(ApplicationPermissions.Users.Manage);
        support.ShouldNotContain(ApplicationPermissions.Kyc.Manage);
        support.ShouldNotContain(ApplicationPermissions.Subscriptions.ManagePlans);
        support.ShouldNotContain(ApplicationPermissions.Payments.AnalyticsRead);
        support.ShouldNotContain(ApplicationPermissions.Users.AnalyticsRead);
        compliance.ShouldNotContain(ApplicationPermissions.Payments.AnalyticsRead);

        // Cross-tenant invoice and receipt reads contain financial data and are limited to finance and administrators.
        finance.ShouldContain(ApplicationPermissions.FinancialDocuments.Read);
        support.ShouldNotContain(ApplicationPermissions.FinancialDocuments.Read);
        administrator.ShouldContain(ApplicationPermissions.FinancialDocuments.Read);
        compliance.ShouldNotContain(ApplicationPermissions.FinancialDocuments.Read);
        compliance.ShouldNotContain(ApplicationPermissions.Users.AnalyticsRead);
        finance.ShouldNotContain(ApplicationPermissions.Users.AnalyticsRead);

        // Performing administrative mutations does not grant reading or exporting the audit journal.
        administrator.ShouldContain(ApplicationPermissions.Audit.Read);
        administrator.ShouldContain(ApplicationPermissions.Audit.Export);
        foreach (var delegated in new[] { compliance, finance, support })
        {
            delegated.ShouldNotContain(ApplicationPermissions.Audit.Read);
            delegated.ShouldNotContain(ApplicationPermissions.Audit.Export);
        }

        // Every role that reads subscription analytics can resolve tenants for the tenant filter; tenant lookup
        // is never granted to roles without an administrative subscription use for it.
        foreach (var role in ApplicationRoles.All)
        {
            var permissions = RolePermissionMappings.ForRole(role);
            if (permissions.Contains(ApplicationPermissions.Subscriptions.AnalyticsRead))
            {
                permissions.ShouldContain(ApplicationPermissions.Tenants.Read, role);
            }
        }

        finance.ShouldContain(ApplicationPermissions.Tenants.Read);
        administrator.ShouldContain(ApplicationPermissions.Tenants.Read);
        support.ShouldNotContain(ApplicationPermissions.Tenants.Read);
        compliance.ShouldNotContain(ApplicationPermissions.Tenants.Read);

        var combined = RolePermissionMappings.ForRoles(
            [ApplicationRoles.ComplianceOfficer, ApplicationRoles.FinanceOfficer]);
        combined.ShouldContain(ApplicationPermissions.Kyc.Manage);
        combined.ShouldContain(ApplicationPermissions.Payments.Manage);
    }
}
