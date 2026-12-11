using BackendProjectTemplate.Domain.Authentication.Entities;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Infrastructure.Authentication;
using BackendProjectTemplate.Infrastructure.Persistence;
using BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Authentication.Permissions;

/// <summary>
/// The caller's effective administrative authorization comes from current Identity role membership on every
/// request, so role changes apply to an already issued access token and unusable accounts never look like an
/// ordinary customer.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_GettingCurrentPermissions_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture)
{
    [Fact]
    public async Task ReturnAnIneligibleNonCacheableSuccessForAnOrdinaryCustomer()
    {
        await AuthenticateAsync();

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        var body = await ShouldBePermissionsAsync(response, false, [], []);
        response.Headers.CacheControl.ShouldNotBeNull();
        response.Headers.CacheControl.NoStore.ShouldBeTrue();
        body.ShouldNotContain(AdminUserId.ToString(), Case.Insensitive);
        body.ShouldNotContain(AdminStakeholderId.ToString(), Case.Insensitive);
        body.ShouldNotContain("@", Case.Sensitive);
    }

    [Theory]
    [InlineData(ApplicationRoles.Administrator)]
    [InlineData(ApplicationRoles.ComplianceOfficer)]
    [InlineData(ApplicationRoles.FinanceOfficer)]
    [InlineData(ApplicationRoles.SupportAgent)]
    public async Task ReturnTheCataloguedPermissionsForEachAdministrativeRole(string role)
    {
        await AuthenticateAsync();
        await GrantRoleAsync(role);

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await ShouldBePermissionsAsync(
            response,
            true,
            [role],
            RolePermissionMappings.ForRole(role).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task ReflectRoleGrantsAndRevocationsWithoutANewAccessToken()
    {
        await AuthenticateAsync();
        var originalToken = Client.DefaultRequestHeaders.Authorization;

        using (var before = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1))
        {
            await ShouldBePermissionsAsync(before, false, [], []);
        }

        await GrantRoleAsync(ApplicationRoles.FinanceOfficer);
        Client.DefaultRequestHeaders.Authorization.ShouldBe(originalToken);
        using (var granted = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1))
        {
            await ShouldBePermissionsAsync(
                granted,
                true,
                [ApplicationRoles.FinanceOfficer],
                RolePermissionMappings.ForRole(ApplicationRoles.FinanceOfficer).Order(StringComparer.Ordinal).ToArray());
        }

        await RevokeRoleAsync(ApplicationRoles.FinanceOfficer);
        Client.DefaultRequestHeaders.Authorization.ShouldBe(originalToken);
        using var revoked = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);
        await ShouldBePermissionsAsync(revoked, false, [], []);
    }

    [Fact]
    public async Task ReturnTheDeduplicatedUnionForSeveralRoles()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.SupportAgent);
        await GrantRoleAsync(ApplicationRoles.ComplianceOfficer);

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await ShouldBePermissionsAsync(
            response,
            true,
            [ApplicationRoles.ComplianceOfficer, ApplicationRoles.SupportAgent],
            ["financial-documents.read", "kyc.manage", "kyc.read", "subscriptions.read", "users.read"]);
    }

    [Fact]
    public async Task SucceedWithoutAStepUpProof()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        using var client = CreateClientWithoutStepUpProof();

        using var response = await client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RejectMissingAndInvalidAccessTokens()
    {
        using (var anonymous = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1))
        {
            await anonymous.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "authentication_required");
        }

        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJub2JvZHkifQ.invalid-signature");
        using var invalid = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);
        await invalid.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "invalid_access_token");
    }

    [Fact]
    public async Task RejectAnExpiredAccessToken()
    {
        await AuthenticateAsync();
        using (var scope = CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var sessionId = await dbContext.AuthenticationSessions
                .Where(session => session.StakeholderId == AdminStakeholderId)
                .Select(session => session.Id)
                .SingleAsync();
            var user = await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>()
                .FindByIdAsync(AdminUserId.ToString());
            var generator = new JwtTokenGenerator(
                scope.ServiceProvider.GetRequiredService<IOptions<JwtOptions>>(),
                new PastTimeProvider(DateTimeOffset.UtcNow.AddHours(-1)));
            var expired = generator.Generate(user!, AdminStakeholderId, sessionId, [ApplicationRoles.Administrator]);
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", expired.Value);
        }

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "invalid_access_token");
    }

    [Fact]
    public async Task RejectARevokedSession()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        using (var logout = await Client.PostAsync(EndpointUrl.Sessions.LogoutV1, content: null))
        {
            logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "session_inactive");
    }

    [Fact]
    public async Task RejectAnExpiredSession()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        using (var scope = CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var expiredAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            (await dbContext.AuthenticationSessions
                .Where(session => session.StakeholderId == AdminStakeholderId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.ExpiresAtUtc, expiredAt)))
                .ShouldBe(1);
        }

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "session_inactive");
    }

    [Fact]
    public async Task RejectAnAdministrativelyLockedAccountWhoseSessionIsStillActive()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        using (var scope = CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = await userManager.FindByIdAsync(AdminUserId.ToString());
            user!.LockAdministratively(Guid.CreateVersion7(), DateTimeOffset.UtcNow).ShouldBeTrue();
            (await userManager.UpdateAsync(user)).Succeeded.ShouldBeTrue();
        }

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task RejectADeletedAccountWhoseSessionIsStillActive()
    {
        await AuthenticateAsync();
        await GrantRoleAsync(ApplicationRoles.Administrator);
        await SetDeletedAsync(true);

        try
        {
            using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

            await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "authentication_required");
        }
        finally
        {
            // Restore the row so the base cleanup, which reads through the soft-delete filter, removes it.
            await SetDeletedAsync(false);
        }
    }

    [Fact]
    public async Task RequireTheTenantHeaderLikeEveryOtherApiEndpoint()
    {
        await AuthenticateAsync();
        using var client = CreateRawClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;

        using var response = await client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "tenant_header_required");
    }

    private async Task SetDeletedAsync(bool deleted)
    {
        using var scope = CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await dbContext.Users.IgnoreQueryFilters()
            .Where(user => user.Id == AdminUserId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.IsDeleted, deleted)))
            .ShouldBe(1);
    }

    private static async Task<string> ShouldBePermissionsAsync(
        HttpResponseMessage response,
        bool expectedEligibility,
        string[] expectedRoles,
        string[] expectedPermissions)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        root.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["isAdminPortalEligible", "roles", "permissions"]);
        root.GetProperty("isAdminPortalEligible").GetBoolean().ShouldBe(expectedEligibility);
        root.GetProperty("roles").EnumerateArray().Select(item => item.GetString()).ShouldBe(expectedRoles);
        root.GetProperty("permissions").EnumerateArray().Select(item => item.GetString()).ShouldBe(expectedPermissions);
        return body;
    }

    private sealed class PastTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
