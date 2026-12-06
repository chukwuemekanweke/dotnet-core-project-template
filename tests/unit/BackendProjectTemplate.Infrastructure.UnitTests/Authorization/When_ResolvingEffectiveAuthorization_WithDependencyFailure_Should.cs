using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using NSubstitute;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_ResolvingEffectiveAuthorization_WithDependencyFailure_Should
{
    [Fact]
    public async Task PropagateAUserLookupFailure()
    {
        var userManager = UserManagerSubstitute.Create();
        userManager.FindByIdAsync(Arg.Any<string>())
            .Returns<Task<AppUser?>>(_ => throw new InvalidOperationException("Identity unavailable"));
        var sut = new IdentityUserPermissionService(userManager);

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.GetEffectiveAuthorizationAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task PropagateARoleMembershipFailure()
    {
        var user = AppUser.Create("role-failure@example.com");
        var userManager = UserManagerSubstitute.Create();
        userManager.FindByIdAsync(user.Id.ToString()).Returns(user);
        userManager.GetRolesAsync(user)
            .Returns<Task<IList<string>>>(_ => throw new InvalidOperationException("Identity unavailable"));
        var sut = new IdentityUserPermissionService(userManager);

        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.GetEffectiveAuthorizationAsync(user.Id, CancellationToken.None));
        // Permission checks still surface the failure to their authorization handlers, which deny.
        await Should.ThrowAsync<InvalidOperationException>(
            () => sut.HasPermissionAsync(user.Id, ApplicationPermissions.Users.Read, CancellationToken.None));
    }

    [Fact]
    public async Task HonourCancellationBeforeQueryingIdentity()
    {
        var userManager = UserManagerSubstitute.Create();
        var sut = new IdentityUserPermissionService(userManager);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => sut.GetEffectiveAuthorizationAsync(Guid.CreateVersion7(), cancellation.Token));
        await userManager.DidNotReceive().FindByIdAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task NotQueryIdentityForUnregisteredPermissionChecks()
    {
        var userManager = UserManagerSubstitute.Create();
        var sut = new IdentityUserPermissionService(userManager);

        (await sut.HasPermissionAsync(Guid.CreateVersion7(), "users.unknown", CancellationToken.None)).ShouldBeFalse();
        await userManager.DidNotReceive().FindByIdAsync(Arg.Any<string>());
    }
}
