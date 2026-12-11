using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_ResolvingEffectiveAuthorization_ForAdministrativeRoles_Should
{
    public static TheoryData<string, string[]> RestrictedRoles => new()
    {
        {
            ApplicationRoles.ComplianceOfficer,
            ["kyc.manage", "kyc.read", "users.read"]
        },
        {
            ApplicationRoles.FinanceOfficer,
            [
                "financial-documents.read",
                "payments.analytics.read",
                "payments.manage",
                "payments.read",
                "subscriptions.allocate",
                "subscriptions.analytics.read",
                "subscriptions.manage",
                "subscriptions.read",
                "tenants.read"
            ]
        },
        {
            ApplicationRoles.SupportAgent,
            ["financial-documents.read", "subscriptions.read", "users.read"]
        }
    };

    [Theory]
    [MemberData(nameof(RestrictedRoles))]
    public async Task ReturnTheExactMappedPermissionsForEachRestrictedRole(string role, string[] expectedPermissions)
    {
        var user = AppUser.Create($"{role.ToLowerInvariant()}@example.com");
        var sut = new IdentityUserPermissionService(UserManagerSubstitute.WithRoles(user, role));

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.Status.ShouldBe(EffectiveAuthorizationStatus.Resolved);
        result.HasAdministrativeRole.ShouldBeTrue();
        result.Roles.ShouldBe([role]);
        result.Permissions.ShouldBe(expectedPermissions);
    }

    [Fact]
    public async Task GrantEveryCataloguedPermissionToAdministrator()
    {
        var user = AppUser.Create("administrator@example.com");
        var sut = new IdentityUserPermissionService(UserManagerSubstitute.WithRoles(user, ApplicationRoles.Administrator));

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.Roles.ShouldBe([ApplicationRoles.Administrator]);
        result.Permissions.ShouldBe(ApplicationPermissions.All.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ReturnASortedDeduplicatedUnionForSeveralRoles()
    {
        var user = AppUser.Create("multi-role@example.com");
        var sut = new IdentityUserPermissionService(UserManagerSubstitute.WithRoles(
            user,
            ApplicationRoles.SupportAgent,
            ApplicationRoles.FinanceOfficer,
            ApplicationRoles.SupportAgent));

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.Roles.ShouldBe([ApplicationRoles.FinanceOfficer, ApplicationRoles.SupportAgent]);
        result.Permissions.ShouldBe(
            RolePermissionMappings.ForRole(ApplicationRoles.FinanceOfficer)
                .Union(RolePermissionMappings.ForRole(ApplicationRoles.SupportAgent))
                .Order(StringComparer.Ordinal));
        result.Permissions.ShouldBeUnique();
        result.Permissions.Count(permission => permission == ApplicationPermissions.Subscriptions.Read).ShouldBe(1);
    }

    [Fact]
    public async Task OrderRolesAndPermissionsOrdinallyRegardlessOfMembershipOrder()
    {
        var user = AppUser.Create("ordering@example.com");
        var roles = ApplicationRoles.All.ToArray();
        var forward = await new IdentityUserPermissionService(UserManagerSubstitute.WithRoles(user, roles))
            .GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);
        var reversed = await new IdentityUserPermissionService(UserManagerSubstitute.WithRoles(user, roles.Reverse().ToArray()))
            .GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        forward.Roles.ShouldBe(["Administrator", "ComplianceOfficer", "FinanceOfficer", "SupportAgent"]);
        reversed.Roles.ShouldBe(forward.Roles);
        reversed.Permissions.ShouldBe(forward.Permissions);
        forward.Permissions.ShouldBe(forward.Permissions.Order(StringComparer.Ordinal));
    }
}
