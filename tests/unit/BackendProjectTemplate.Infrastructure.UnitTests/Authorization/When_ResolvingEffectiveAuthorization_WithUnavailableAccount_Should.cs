using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using NSubstitute;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_ResolvingEffectiveAuthorization_WithUnavailableAccount_Should
{
    [Fact]
    public async Task ReportAMissingUserAsUnavailableRatherThanAnEmptyResult()
    {
        var userManager = UserManagerSubstitute.Create();
        var sut = new IdentityUserPermissionService(userManager);

        var result = await sut.GetEffectiveAuthorizationAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.Status.ShouldBe(EffectiveAuthorizationStatus.AccountUnavailable);
        result.HasAdministrativeRole.ShouldBeFalse();
        result.Roles.ShouldBeEmpty();
        result.Permissions.ShouldBeEmpty();
        await userManager.DidNotReceive().GetRolesAsync(Arg.Any<AppUser>());
    }

    [Fact]
    public async Task ReportADeletedAdministratorAsUnavailable()
    {
        var user = AppUser.Create("deleted-admin@example.com");
        user.SetDeletedAudit(DateTimeOffset.UtcNow, "tests");

        await AssertUnavailableAsync(user);
    }

    [Fact]
    public async Task ReportAnAdministrativelyLockedAdministratorAsUnavailable()
    {
        var user = AppUser.Create("locked-admin@example.com");
        user.LockAdministratively(Guid.CreateVersion7(), DateTimeOffset.UtcNow).ShouldBeTrue();

        await AssertUnavailableAsync(user);
    }

    private static async Task AssertUnavailableAsync(AppUser user)
    {
        var userManager = UserManagerSubstitute.WithRoles(user, ApplicationRoles.Administrator);
        var sut = new IdentityUserPermissionService(userManager);

        var result = await sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None);

        result.ShouldBe(EffectiveAuthorizationResult.AccountUnavailable);
        await userManager.DidNotReceive().GetRolesAsync(Arg.Any<AppUser>());
        // The existing permission checks keep failing closed for the same accounts.
        (await sut.HasPermissionAsync(user.Id, ApplicationPermissions.Users.Read, CancellationToken.None)).ShouldBeFalse();
        (await sut.HasAnyPermissionAsync(user.Id, ApplicationPermissions.All.ToArray(), CancellationToken.None)).ShouldBeFalse();
    }
}
