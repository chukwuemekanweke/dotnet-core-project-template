using BackendProjectTemplate.WebAPI.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;
using System.Diagnostics;

namespace BackendProjectTemplate.WebAPI.UnitTests.Infrastructure;

public sealed class When_HandlingUnhandledException_WithCancelledRequest_Should
{
    [Fact]
    public async Task EndTheRequestWithoutAProblemBodyOrErrorSpan()
    {
        var problemDetailsService = Substitute.For<IProblemDetailsService>();
        var handler = new GlobalExceptionHandler(Substitute.For<ILogger<GlobalExceptionHandler>>(), problemDetailsService);
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var httpContext = new DefaultHttpContext { RequestAborted = aborted.Token };

        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);
        using var activitySource = new ActivitySource(nameof(When_HandlingUnhandledException_WithCancelledRequest_Should));
        using var activity = activitySource.StartActivity("cancelled-request");

        var handled = await handler.TryHandleAsync(httpContext, new OperationCanceledException(aborted.Token), CancellationToken.None);

        handled.ShouldBeTrue();
        httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status499ClientClosedRequest);
        activity.ShouldNotBeNull();
        activity.Status.ShouldBe(ActivityStatusCode.Unset);
        await problemDetailsService.DidNotReceive().WriteAsync(Arg.Any<ProblemDetailsContext>());
    }
}
