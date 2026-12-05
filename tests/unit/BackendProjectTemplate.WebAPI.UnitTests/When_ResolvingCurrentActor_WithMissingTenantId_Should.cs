using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests;

public sealed class When_ResolvingCurrentActor_WithMissingTenantId_Should
{
    [Fact]
    public async Task ReturnBadRequest()
    {
        var currentActorAccessor = Substitute.For<ICurrentActorAccessor>();
        var stakeholderRepository = Substitute.For<IStakeholderReadModelRepository>();
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/v1/test";

        var nextWasCalled = false;
        var sut = new CurrentActorMiddleware(_ =>
        {
            nextWasCalled = true;
            return Task.CompletedTask;
        });

        await sut.InvokeAsync(httpContext, currentActorAccessor, stakeholderRepository, problemDetailsService);

        nextWasCalled.ShouldBeFalse();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status400BadRequest);
        await problemDetailsService.Received(1).WriteAsync(Arg.Is<ProblemDetailsContext>(context =>
            context.ProblemDetails.Status == StatusCodes.Status400BadRequest &&
            context.ProblemDetails.Title == "Missing tenant identifier" &&
            (string?)context.ProblemDetails.Extensions["code"] == "tenant_header_required"));
    }
}
