using BackendProjectTemplate.Application.Authentication.Features.GetCurrentPermissions;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.Features.Authentication.Permissions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Authentication.Permissions;

public sealed class When_GettingCurrentPermissions_Should
{
    private readonly IUserPermissionService _permissionService = Substitute.For<IUserPermissionService>();
    private readonly Guid _appUserId = Guid.CreateVersion7();

    [Fact]
    public async Task ReturnTheCallersResolvedAuthorization()
    {
        var permissions = RolePermissionMappings.ForRole(ApplicationRoles.FinanceOfficer).Order(StringComparer.Ordinal).ToArray();
        _permissionService.GetEffectiveAuthorizationAsync(_appUserId, Arg.Any<CancellationToken>())
            .Returns(EffectiveAuthorizationResult.Resolved([ApplicationRoles.FinanceOfficer], permissions));

        var result = await CreateController(new Claim(JwtRegisteredClaimNames.Sub, _appUserId.ToString()))
            .Get(CancellationToken.None);

        var response = result.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<CurrentPermissionsResponse>();
        response.IsAdminPortalEligible.ShouldBeTrue();
        response.Roles.ShouldBe([ApplicationRoles.FinanceOfficer]);
        response.Permissions.ShouldBe(permissions);
    }

    [Fact]
    public async Task ReturnAnIneligibleSuccessForACustomer()
    {
        _permissionService.GetEffectiveAuthorizationAsync(_appUserId, Arg.Any<CancellationToken>())
            .Returns(EffectiveAuthorizationResult.Resolved([], []));

        var result = await CreateController(new Claim(ClaimTypes.NameIdentifier, _appUserId.ToString()))
            .Get(CancellationToken.None);

        var response = result.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<CurrentPermissionsResponse>();
        response.IsAdminPortalEligible.ShouldBeFalse();
        response.Roles.ShouldBeEmpty();
        response.Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task RejectAnUnavailableAccountWithAnAuthenticationProblem()
    {
        _permissionService.GetEffectiveAuthorizationAsync(_appUserId, Arg.Any<CancellationToken>())
            .Returns(EffectiveAuthorizationResult.AccountUnavailable);

        var result = await CreateController(new Claim(JwtRegisteredClaimNames.Sub, _appUserId.ToString()))
            .Get(CancellationToken.None);

        result.Result.ShouldBeProblem(StatusCodes.Status401Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task RejectAPrincipalWithoutAnIdentityUserSubject()
    {
        var result = await CreateController(new Claim("stakeholder_id", Guid.CreateVersion7().ToString()))
            .Get(CancellationToken.None);

        result.Result.ShouldBeProblem(StatusCodes.Status401Unauthorized, "authentication_required");
        await _permissionService.DidNotReceiveWithAnyArgs().GetEffectiveAuthorizationAsync(default, default);
    }

    private CurrentPermissionsController CreateController(params Claim[] claims) =>
        new CurrentPermissionsController(new GetCurrentPermissionsHandler(_permissionService))
            .WithHttpContext(new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "tests"))
            });
}
