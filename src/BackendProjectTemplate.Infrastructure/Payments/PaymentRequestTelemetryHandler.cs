using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Payments;
using System.Diagnostics;

namespace BackendProjectTemplate.Infrastructure.Payments;

public sealed class PaymentRequestTelemetryHandler(ICustomTelemetryContext telemetry, string provider) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var outcome = "Exception";
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            outcome = (int)response.StatusCode switch
            {
                408 or 504 => "Timeout",
                >= 200 and < 300 => "Success",
                _ => "HttpError"
            };
            return response;
        }
        catch (Exception exception) when (exception is TimeoutException || exception.InnerException is TimeoutException)
        {
            outcome = "Timeout";
            throw;
        }
        catch (OperationCanceledException)
        {
            // HttpClient's linked token also covers its own timeout.
            outcome = "CancelledOrTimeout";
            throw;
        }
        finally
        {
            telemetry.RecordPaymentEvent("payment.provider.request", new()
            {
                ["provider"] = provider,
                ["outcome"] = outcome
            }, started);
        }
    }
}
