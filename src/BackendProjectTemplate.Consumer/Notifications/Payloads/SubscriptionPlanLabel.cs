using BackendProjectTemplate.Domain.Common.Localization;
using BackendProjectTemplate.Domain.Subscriptions;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal static class SubscriptionPlanLabel
{
    /// <summary>"Premium · monthly" / "Premium · mensuel".</summary>
    public static string WithInterval(string planName, BillingInterval billingInterval, string language) =>
        $"{planName.Trim()} · {Interval(billingInterval, language)}";

    public static string OnOff(bool value, string language) =>
        IsFrench(language)
            ? value ? "Activé" : "Désactivé"
            : value ? "On" : "Off";

    private static string Interval(BillingInterval billingInterval, string language) =>
        (billingInterval, IsFrench(language)) switch
        {
            (BillingInterval.Yearly, true) => "annuel",
            (BillingInterval.Yearly, false) => "yearly",
            (_, true) => "mensuel",
            _ => "monthly"
        };

    private static bool IsFrench(string? language) =>
        language?.Trim().StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase) == true;
}
