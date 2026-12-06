using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.ApiErrors;
using BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Authentication.Permissions;

/// <summary>
/// A failed authorization lookup must surface as the generic server error, never as a successful response
/// with empty roles that a client could mistake for an ordinary customer.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_GettingCurrentPermissions_WithAuthorizationDependencyFailure_Should(ContainersFixture fixture)
    : AdminSubscriptionIntegrationTestBase(fixture, services =>
    {
        services.RemoveAll<IUserPermissionService>();
        services.AddScoped<IUserPermissionService, UnavailablePermissionService>();
    })
{
    [Fact]
    public async Task ReturnTheSafeInternalErrorProblemInsteadOfAnEmptySuccess()
    {
        await AuthenticateAsync();

        using var response = await Client.GetAsync(EndpointUrl.CurrentUserPermissions.V1);

        await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "internal_error");
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("isAdminPortalEligible", Case.Insensitive);
        body.ShouldNotContain("db.internal", Case.Insensitive);
        body.ShouldNotContain("Password", Case.Sensitive);
    }
}
