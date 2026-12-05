using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shouldly;
using System.Net;

namespace BackendProjectTemplate.WebAPI.IntegrationTests.Subscriptions.AdminSubscriptions.Analytics;

/// <summary>
/// Drill-downs list individual customer records, so aggregate analytics access alone must not open them:
/// they need both <c>subscriptions.analytics.read</c> and <c>subscriptions.read</c>.
/// </summary>
[Collection(nameof(ContainersCollection))]
public sealed class When_DrillingIntoSubscriptionAnalytics_WithIndependentPermissions_Should
    : AdminSubscriptionIntegrationTestBase
{
    private readonly GrantedPermissionService _permissions;

    public When_DrillingIntoSubscriptionAnalytics_WithIndependentPermissions_Should(ContainersFixture fixture)
        : this(fixture, new GrantedPermissionService())
    {
    }

    private When_DrillingIntoSubscriptionAnalytics_WithIndependentPermissions_Should(
        ContainersFixture fixture,
        GrantedPermissionService permissions)
        : base(fixture, services =>
        {
            services.RemoveAll<IUserPermissionService>();
            services.AddSingleton<IUserPermissionService>(permissions);
        })
    {
        _permissions = permissions;
    }

    [Fact]
    public async Task RequireRecordAccessInAdditionToAnalyticsAccess()
    {
        // Given
        using (var anonymous = await Client.GetAsync(SubscriptionsUrl()))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await AuthenticateAsync();

        // Then: analytics alone opens the aggregates but not the records behind them.
        Grant(ApplicationPermissions.Subscriptions.AnalyticsRead);
        (await StatusAsync($"{EndpointUrl.AdminSubscriptionAnalytics.SummaryV1}?tenantId={TargetTenantId}"))
            .ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(SubscriptionsUrl())).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(RenewalRecordsUrl())).ShouldBe(HttpStatusCode.Forbidden);

        // Then: record access alone does not open analytics drill-downs either.
        Grant(ApplicationPermissions.Subscriptions.Read);
        (await StatusAsync(SubscriptionsUrl())).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(RenewalRecordsUrl())).ShouldBe(HttpStatusCode.Forbidden);

        // Then: both together open them.
        Grant(ApplicationPermissions.Subscriptions.AnalyticsRead, ApplicationPermissions.Subscriptions.Read);
        (await StatusAsync(SubscriptionsUrl())).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(RenewalRecordsUrl())).ShouldBe(HttpStatusCode.OK);
    }

    private void Grant(params string[] permissions) => _permissions.Grant(AdminUserId, permissions);

    private string SubscriptionsUrl() =>
        $"{EndpointUrl.AdminSubscriptionAnalytics.SubscriptionsV1}?tenantId={TargetTenantId}&metric=Active";

    private string RenewalRecordsUrl() =>
        $"{EndpointUrl.AdminSubscriptionAnalytics.RenewalRecordsV1}?tenantId={TargetTenantId}&outcome=Failed";

    private async Task<HttpStatusCode> StatusAsync(string url)
    {
        using var client = CreateClientWithoutStepUpProof();
        using var response = await client.GetAsync(url);
        return response.StatusCode;
    }
}
