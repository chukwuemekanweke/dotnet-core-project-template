using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Payments.Entities;
using System.Diagnostics;
using System.Globalization;

namespace BackendProjectTemplate.Domain.Payments;

public static class PaymentTelemetry
{
    public static void RecordPayment(this ICustomTelemetryContext telemetry, PaymentTransaction payment,
        string provider, string currency, string source)
    {
        telemetry.RecordPaymentEvent("payment.saved", new()
        {
            ["provider"] = provider,
            ["currency_code"] = currency,
            ["payment_intent"] = payment.PaymentIntent.ToString(),
            ["amount_major"] = payment.Amount.ToString(CultureInfo.InvariantCulture),
            ["outcome"] = payment.PaymentStatus.ToString(),
            ["origin"] = source
        });
    }

    public static void RecordPaymentEvent(this ICustomTelemetryContext telemetry, string name,
        Dictionary<string, string> properties, long? started = null)
    {
        try
        {
            if (started.HasValue)
            {
                properties["duration_ms"] = Stopwatch.GetElapsedTime(started.Value).TotalMilliseconds.ToString(CultureInfo.InvariantCulture);
            }

            telemetry.AddCustomEvent(name, properties);
        }
        catch (Exception)
        {
            // Diagnostics must never change a payment result or cause a message retry.
        }
    }
}
