using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests;

public sealed class When_ResolvingCurrentActor_WithoutMatchedEndpoint_Should
{
    [Fact]
    public async Task LeaveUnknownRoutesToRoutingInsteadOfRequiringATenant()
    {
        var currentActorAccessor = Substitute.For<ICurrentActorAccessor>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/v1/does-not-exist";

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

        nextWasCalled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }
}
