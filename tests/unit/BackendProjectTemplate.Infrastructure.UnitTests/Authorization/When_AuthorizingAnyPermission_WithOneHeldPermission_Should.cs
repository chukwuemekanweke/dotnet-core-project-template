using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_AuthorizingAnyPermission_WithOneHeldPermission_Should
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SucceedOnlyWhenThePermissionServiceConfirmsOneOfTheListedPermissions(bool holdsAny)
    {
        var userId = Guid.CreateVersion7();
        var permissions = PermissionPolicyNames.AnyPermissionPolicies[PermissionPolicyNames.TenantDirectoryRead];
        var requirement = new AnyPermissionRequirement(permissions);
        var permissionService = Substitute.For<IUserPermissionService>();
        permissionService
            .HasAnyPermissionAsync(
                userId,
                Arg.Is<IReadOnlyCollection<string>>(set => set.SequenceEqual(permissions)),
                Arg.Any<CancellationToken>())
            .Returns(holdsAny);
        var context = new AuthorizationHandlerContext(
            [requirement],
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(JwtRegisteredClaimNames.Sub, userId.ToString())],
                "tests")),
            null);
        var sut = new AnyPermissionAuthorizationHandler(
            permissionService,
            Substitute.For<ILogger<AnyPermissionAuthorizationHandler>>());

        await sut.HandleAsync(context);

        context.HasSucceeded.ShouldBe(holdsAny);
    }
}
