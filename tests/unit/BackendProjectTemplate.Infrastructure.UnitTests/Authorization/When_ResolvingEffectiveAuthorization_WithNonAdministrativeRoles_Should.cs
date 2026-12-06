using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_ResolvingEffectiveAuthorization_WithNonAdministrativeRoles_Should
{
    [Fact]
    public async Task ResolveACustomerWithoutRolesAsEligibleButNotAdministrative()
    {
        var user = AppUser.Create("customer@example.com");
        var sut = new IdentityUserPermissionService(UserManagerSubstitute.WithRoles(user));

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.Status.ShouldBe(EffectiveAuthorizationStatus.Resolved);
        result.HasAdministrativeRole.ShouldBeFalse();
        result.Roles.ShouldBeEmpty();
        result.Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoreUnknownRolesEntirely()
    {
        var user = AppUser.Create("unknown-role@example.com");
        // Role names are matched ordinally, so a differently cased catalogue name is unknown too.
        var sut = new IdentityUserPermissionService(
            UserManagerSubstitute.WithRoles(user, "Customer", "administrator", "SuperUser"));

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.Status.ShouldBe(EffectiveAuthorizationStatus.Resolved);
        result.HasAdministrativeRole.ShouldBeFalse();
        result.Roles.ShouldBeEmpty();
        result.Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReportOnlyTheAdministrativeRolesWhenMixedWithUnknownRoles()
    {
        var user = AppUser.Create("mixed-role@example.com");
        var sut = new IdentityUserPermissionService(
            UserManagerSubstitute.WithRoles(user, "SuperUser", ApplicationRoles.SupportAgent, "Customer"));

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.HasAdministrativeRole.ShouldBeTrue();
        result.Roles.ShouldBe([ApplicationRoles.SupportAgent]);
        result.Permissions.ShouldBe(
            RolePermissionMappings.ForRole(ApplicationRoles.SupportAgent).Order(StringComparer.Ordinal));
    }
}
