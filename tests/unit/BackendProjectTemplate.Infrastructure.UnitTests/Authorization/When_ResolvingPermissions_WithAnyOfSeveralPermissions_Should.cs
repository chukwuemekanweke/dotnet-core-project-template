using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_ResolvingPermissions_WithAnyOfSeveralPermissions_Should
{
    [Theory]
    [InlineData(ApplicationRoles.FinanceOfficer, true)]
    [InlineData(ApplicationRoles.Administrator, true)]
    [InlineData(ApplicationRoles.SupportAgent, false)]
    [InlineData(ApplicationRoles.ComplianceOfficer, false)]
    public async Task MatchWhenCurrentRolesGrantAnyRegisteredPermission(string role, bool expected)
    {
        var user = AppUser.Create("any-permission@example.com");
        var userManager = CreateUserManager();
        userManager.FindByIdAsync(user.Id.ToString()).Returns(user);
        userManager.GetRolesAsync(user).Returns([role]);
        var sut = new IdentityUserPermissionService(userManager);

        var result = await sut.HasAnyPermissionAsync(
            user.Id,
            PermissionPolicyNames.AnyPermissionPolicies[PermissionPolicyNames.TenantDirectoryRead],
            CancellationToken.None);

        result.ShouldBe(expected);
    }

    [Fact]
    public async Task IgnoreUnknownPermissionsAndDenyEmptySets()
    {
        var user = AppUser.Create("any-permission-unknown@example.com");
        var userManager = CreateUserManager();
        userManager.FindByIdAsync(user.Id.ToString()).Returns(user);
        userManager.GetRolesAsync(user).Returns([ApplicationRoles.Administrator]);
        var sut = new IdentityUserPermissionService(userManager);

        (await sut.HasAnyPermissionAsync(user.Id, ["tenants.unknown"], CancellationToken.None)).ShouldBeFalse();
        (await sut.HasAnyPermissionAsync(user.Id, [], CancellationToken.None)).ShouldBeFalse();
        (await sut.HasAnyPermissionAsync(
            user.Id,
            ["tenants.unknown", ApplicationPermissions.Tenants.Read],
            CancellationToken.None)).ShouldBeTrue();
    }

    private static UserManager<AppUser> CreateUserManager() =>
        Substitute.For<UserManager<AppUser>>(
            Substitute.For<IUserStore<AppUser>>(),
            Options.Create(new IdentityOptions()),
            Substitute.For<IPasswordHasher<AppUser>>(),
            Array.Empty<IUserValidator<AppUser>>(),
            Array.Empty<IPasswordValidator<AppUser>>(),
            Substitute.For<ILookupNormalizer>(),
            new IdentityErrorDescriber(),
            Substitute.For<IServiceProvider>(),
            Substitute.For<ILogger<UserManager<AppUser>>>());
}
