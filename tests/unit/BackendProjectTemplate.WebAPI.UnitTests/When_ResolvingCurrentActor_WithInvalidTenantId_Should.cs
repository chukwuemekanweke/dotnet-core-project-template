using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests;

public sealed class When_ResolvingCurrentActor_WithInvalidTenantId_Should
{
    [Fact]
    public async Task ReturnATenantHeaderRequiredProblem()
    {
        var currentActorAccessor = Substitute.For<ICurrentActorAccessor>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var httpContext = CurrentActorMiddlewareTestContext.CreateControllerRequest("/api/v1/test");
        httpContext.Request.Headers["X-Tenant-Id"] = "not-a-guid";

        var nextWasCalled = false;
        var sut = new CurrentActorMiddleware(_ =>
        {
            nextWasCalled = true;
            return Task.CompletedTask;
        });

        await sut.InvokeAsync(
            httpContext,
            currentActorAccessor,
            stakeholderRepository,
            CurrentActorMiddlewareTestContext.CreateTelemetryContext());

        nextWasCalled.ShouldBeFalse();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        ApiErrorsTestContext.ReadProblem(httpContext).GetProperty("code").GetString().ShouldBe("tenant_header_required");
    }
}
