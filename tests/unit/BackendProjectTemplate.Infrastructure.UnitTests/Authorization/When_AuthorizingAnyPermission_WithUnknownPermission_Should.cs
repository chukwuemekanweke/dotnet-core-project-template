using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Authorization;

public sealed class When_AuthorizingAnyPermission_WithUnknownPermission_Should
{
    [Fact]
    public async Task DenyWithoutConsultingThePermissionService()
    {
        var userId = Guid.CreateVersion7();
        var requirement = new AnyPermissionRequirement([ApplicationPermissions.Tenants.Read, "tenants.unknown"]);
        var permissionService = Substitute.For<IUserPermissionService>();
        permissionService
            .HasAnyPermissionAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(true);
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

        context.HasSucceeded.ShouldBeFalse();
        await permissionService.DidNotReceive().HasAnyPermissionAsync(
            Arg.Any<Guid>(),
            Arg.Any<IReadOnlyCollection<string>>(),
            Arg.Any<CancellationToken>());
    }
}
