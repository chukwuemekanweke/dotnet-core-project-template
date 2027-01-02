using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Payments;

namespace BackendProjectTemplate.Application.Payments.Features.ProcessPaymentWebhook;

internal static class PaymentWebhookTelemetry
{
    public static async Task SaveAsync(IUnitOfWork unitOfWork, ICustomTelemetryContext telemetry,
        string provider, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            telemetry.RecordPaymentEvent("payment.webhook.save_failed", new() { ["provider"] = provider });
            throw;
        }
    }

    public static async Task<ProcessPaymentWebhookResult> ObserveAsync(ICustomTelemetryContext telemetry,
        string provider, Func<Task<ProcessPaymentWebhookResult>> process)
    {
        telemetry.RecordPaymentEvent("payment.webhook.started", new() { ["provider"] = provider });
        var outcome = "Exception";
        try
        {
            var result = await process();
            outcome = result.Status.ToString();
            return result;
        }
        catch (OperationCanceledException)
        {
            outcome = "Cancelled";
            throw;
        }
        finally
        {
            telemetry.RecordPaymentEvent("payment.webhook.result", new() { ["provider"] = provider, ["outcome"] = outcome });
        }
    }
}
