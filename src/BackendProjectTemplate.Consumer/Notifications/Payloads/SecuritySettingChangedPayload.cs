using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record SecuritySettingChangedPayload(
    string? FirstName,
    string ActivityType,
    DateTimeOffset ChangedAtUtc,
    string? DeviceDescription) : IEmailNotificationPayload
{
    public static bool IsSupported(string activityType) => Describe(activityType, SupportedLanguages.English) is not null;

    public Dictionary<string, string> ToDictionary(string language)
    {
        var (title, description) = Describe(ActivityType, language)
            ?? throw new InvalidOperationException($"Security activity '{ActivityType}' has no notification copy.");

        return new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["ChangeTitle"] = title,
            ["ChangeDescription"] = description,
            ["ChangedAtUtc"] = EmailValueFormatter.FormatDateTime(ChangedAtUtc, language),
            ["DeviceDescription"] = DeviceDescription ?? string.Empty
        };
    }

    // Copy describes only what the activity itself did; it makes no claims about other sessions.
    private static (string Title, string Description)? Describe(string activityType, string language)
    {
        var french = language.StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase);
        return activityType switch
        {
            UserSecurityActivityTypes.PasswordChanged => french
                ? ("Mot de passe modifié", "Le mot de passe de votre compte a été modifié.")
                : ("Password changed", "The password for your account was changed."),
            UserSecurityActivityTypes.PasskeyAdded => french
                ? ("Clé d’accès ajoutée", "Une nouvelle clé d’accès a été ajoutée à votre compte.")
                : ("Passkey added", "A new passkey was added to your account."),
            UserSecurityActivityTypes.PasskeyRemoved => french
                ? ("Clé d’accès supprimée", "Une clé d’accès a été supprimée de votre compte.")
                : ("Passkey removed", "A passkey was removed from your account."),
            UserSecurityActivityTypes.TwoFactorEnabled => french
                ? ("Authentification à deux facteurs activée", "L’authentification à deux facteurs a été activée. Un code de votre application d’authentification vous sera demandé à la connexion.")
                : ("Two-factor authentication turned on", "Two-factor authentication was turned on. You will be asked for a code from your authenticator app when you sign in."),
            UserSecurityActivityTypes.TwoFactorDisabled => french
                ? ("Authentification à deux facteurs désactivée", "L’authentification à deux facteurs a été désactivée pour votre compte.")
                : ("Two-factor authentication turned off", "Two-factor authentication was turned off for your account."),
            UserSecurityActivityTypes.TwoFactorRecoveryCodesRegenerated => french
                ? ("Codes de récupération régénérés", "De nouveaux codes de récupération ont été générés. Les anciens codes ne fonctionnent plus.")
                : ("Recovery codes regenerated", "New recovery codes were generated. Your previous codes no longer work."),
            _ => null
        };
    }
}
