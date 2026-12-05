using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure;
using BackendProjectTemplate.WebAPI.UnitTests.Infrastructure.ApiErrors;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests;

public sealed class When_ResolvingCurrentActor_WithMissingTenantId_Should
{
    [Fact]
    public async Task ReturnATenantHeaderRequiredProblem()
    {
        var currentActorAccessor = Substitute.For<ICurrentActorAccessor>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var httpContext = CurrentActorMiddlewareTestContext.CreateControllerRequest("/api/v1/test");
        httpContext.TraceIdentifier = "0HN-request-7";
        httpContext.Request.Headers["X-Flow-Id"] = "checkout-flow-1";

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
        httpContext.Response.ContentType.ShouldBe("application/problem+json");
        var problem = ApiErrorsTestContext.ReadProblem(httpContext);
        problem.GetProperty("status").GetInt32().ShouldBe(StatusCodes.Status400BadRequest);
        problem.GetProperty("title").GetString().ShouldBe("Missing tenant identifier");
        problem.GetProperty("code").GetString().ShouldBe("tenant_header_required");
        problem.GetProperty("correlationId").GetString().ShouldBe("0HN-request-7");
        problem.GetProperty("flowId").GetString().ShouldBe("checkout-flow-1");
        currentActorAccessor.DidNotReceiveWithAnyArgs().Set(default!, default, default!, default!);
    }
}
