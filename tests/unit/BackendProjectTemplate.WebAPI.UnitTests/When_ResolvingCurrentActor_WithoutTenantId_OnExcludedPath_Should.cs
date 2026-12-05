using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests;

public sealed class When_ResolvingCurrentActor_WithoutTenantId_OnExcludedPath_Should
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/readiness")]
    [InlineData("/metrics")]
    [InlineData("/openapi/v1.json")]
    [InlineData("/scalar")]
    [InlineData("/scalar/v1")]
    [InlineData("/")]
    [InlineData("/api/v1/payments/webhooks/credo")]
    [InlineData("/api/v1/payments/webhooks/safehaven")]
    [InlineData("/api/v1/email-notifications/webhooks/mailtrap")]
    [InlineData("/api/v1/webhooks/kycaid")]
    public async Task AllowRequest(string path)
    {
        var currentActorAccessor = Substitute.For<ICurrentActorAccessor>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var httpContext = CurrentActorMiddlewareTestContext.CreateControllerRequest(path);

        var nextWasCalled = false;
        var sut = new CurrentActorMiddleware(_ =>
        {
            nextWasCalled = true;
            return Task.CompletedTask;
        });

        await sut.InvokeAsync(httpContext, currentActorAccessor, stakeholderRepository, CurrentActorMiddlewareTestContext.CreateTelemetryContext());

        nextWasCalled.ShouldBeTrue();
    }
}
