using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authentication;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authentication;
using Microsoft.Extensions.Options;
using Shouldly;
using System.IdentityModel.Tokens.Jwt;

namespace BackendProjectTemplate.Infrastructure.UnitTests;

public sealed class WhenGeneratingAccessToken_Should
{
    [Fact]
    public void IncludeStakeholderIdClaim()
    {
        var stakeholderId = Guid.CreateVersion7();
        var sessionId = Guid.CreateVersion7();
        var user = AppUser.Create(InfrastructureTestData.Email());

        var token = CreateSut().Generate(user, stakeholderId, sessionId, []);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Value);

        jwt.Claims.Single(claim => claim.Type == CustomClaimTypes.StakeholderId).Value.ShouldBe(stakeholderId.ToString());
        jwt.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Sid).Value.ShouldBe(sessionId.ToString());
        jwt.Claims.ShouldNotContain(claim => claim.Type == "role");
    }

    [Fact]
    public void IncludeRoleClaims()
    {
        var user = AppUser.Create(InfrastructureTestData.Email());

        var token = CreateSut().Generate(
            user,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            [ApplicationRoles.Administrator, ApplicationRoles.Administrator, "Support"]);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Value);

        jwt.Claims.Where(claim => claim.Type == "role").Select(claim => claim.Value)
            .ShouldBe([ApplicationRoles.Administrator, "Support"], ignoreOrder: true);
    }

    private static JwtTokenGenerator CreateSut() =>
        new(
            Options.Create(new JwtOptions
            {
                Issuer = "tests",
                Audience = "tests",
                SigningKey = "unit-test-signing-key-with-at-least-32-bytes"
            }),
            new FakeTimeProvider());

    private sealed class FakeTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 4, 16, 0, 0, 0, TimeSpan.Zero);
    }
}
