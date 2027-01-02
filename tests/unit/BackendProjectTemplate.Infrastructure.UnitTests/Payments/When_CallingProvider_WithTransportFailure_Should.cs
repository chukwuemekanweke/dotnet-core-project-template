using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Infrastructure.Payments;
using NSubstitute;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Payments;

public sealed class When_CallingProvider_WithTransportFailure_Should
{
    [Theory]
    [InlineData("Timeout")]
    [InlineData("Exception")]
    [InlineData("CancelledOrTimeout")]
    public async Task PreserveFailureAndReportOnlyBoundedFields(string outcome)
    {
        var telemetry = Substitute.For<ICustomTelemetryContext>();
        Exception failure = outcome switch
        {
            "Timeout" => new TimeoutException(),
            "Exception" => new HttpRequestException(),
            _ => new OperationCanceledException()
        };
        using var client = new HttpMessageInvoker(new PaymentRequestTelemetryHandler(telemetry, "credo")
        {
            InnerHandler = new FailingHandler(failure)
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.invalid/private-reference");

        var thrown = await Record.ExceptionAsync(() => client.SendAsync(request, CancellationToken.None));

        thrown.ShouldBeSameAs(failure);
        telemetry.Received(1).AddCustomEvent("payment.provider.request",
            Arg.Is<Dictionary<string, string>>(fields => fields.Count == 3 && fields["outcome"] == outcome &&
                fields["provider"] == "credo" && fields.ContainsKey("duration_ms")));
    }

    private sealed class FailingHandler(Exception failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(failure);
    }
}
