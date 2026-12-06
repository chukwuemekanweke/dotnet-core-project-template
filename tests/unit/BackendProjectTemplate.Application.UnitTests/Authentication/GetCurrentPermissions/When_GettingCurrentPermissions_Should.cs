using BackendProjectTemplate.Application.Authentication.Features.GetCurrentPermissions;
using BackendProjectTemplate.Domain.Common.Authorization;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Authentication.GetCurrentPermissions;

public sealed class When_GettingCurrentPermissions_Should
{
    private readonly IUserPermissionService _permissionService = Substitute.For<IUserPermissionService>();
    private readonly Guid _appUserId = Guid.CreateVersion7();

    [Theory]
    [InlineData(ApplicationRoles.Administrator)]
    [InlineData(ApplicationRoles.ComplianceOfficer)]
    [InlineData(ApplicationRoles.FinanceOfficer)]
    [InlineData(ApplicationRoles.SupportAgent)]
    public async Task MarkEveryAdministrativeRoleEligibleWithItsResolvedPermissions(string role)
    {
        var permissions = RolePermissionMappings.ForRole(role).Order(StringComparer.Ordinal).ToArray();
        Resolve(EffectiveAuthorizationResult.Resolved([role], permissions));

        var result = await HandleAsync();

        result.Status.ShouldBe(GetCurrentPermissionsStatus.Success);
        result.IsAdminPortalEligible.ShouldBeTrue();
        result.Roles.ShouldBe([role]);
        result.Permissions.ShouldBe(permissions);
    }

    [Fact]
    public async Task ReturnASuccessfulIneligibleResultForACustomer()
    {
        Resolve(EffectiveAuthorizationResult.Resolved([], []));

        var result = await HandleAsync();

        result.Status.ShouldBe(GetCurrentPermissionsStatus.Success);
        result.IsAdminPortalEligible.ShouldBeFalse();
        result.Roles.ShouldBeEmpty();
        result.Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task DistinguishAnUnavailableAccountFromACustomer()
    {
        Resolve(EffectiveAuthorizationResult.AccountUnavailable);

        var result = await HandleAsync();

        result.Status.ShouldBe(GetCurrentPermissionsStatus.AccountUnavailable);
        result.IsAdminPortalEligible.ShouldBeFalse();
    }

    [Fact]
    public async Task PropagateDependencyFailuresInsteadOfReturningAnEmptyResult()
    {
        _permissionService.GetEffectiveAuthorizationAsync(_appUserId, Arg.Any<CancellationToken>())
            .Returns<Task<EffectiveAuthorizationResult>>(_ => throw new InvalidOperationException("Identity unavailable"));

        await Should.ThrowAsync<InvalidOperationException>(HandleAsync);
    }

    [Fact]
    public async Task ResolveTheQueriedIdentityUserWithTheCallerCancellationToken()
    {
        using var cancellation = new CancellationTokenSource();
        Resolve(EffectiveAuthorizationResult.Resolved([], []));

        await new GetCurrentPermissionsHandler(_permissionService)
            .HandleAsync(new GetCurrentPermissionsQuery(_appUserId), cancellation.Token);

        await _permissionService.Received(1).GetEffectiveAuthorizationAsync(_appUserId, cancellation.Token);
    }

    private void Resolve(EffectiveAuthorizationResult authorization) =>
        _permissionService.GetEffectiveAuthorizationAsync(_appUserId, Arg.Any<CancellationToken>()).Returns(authorization);

    private Task<GetCurrentPermissionsResult> HandleAsync() =>
        new GetCurrentPermissionsHandler(_permissionService)
            .HandleAsync(new GetCurrentPermissionsQuery(_appUserId), CancellationToken.None);
}
