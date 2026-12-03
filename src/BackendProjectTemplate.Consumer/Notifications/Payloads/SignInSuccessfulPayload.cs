using BackendProjectTemplate.Contracts.Events;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal sealed record SignInSuccessfulPayload(
    string? FirstName,
    DateTimeOffset SignedInAtUtc,
    string? SignInMethod,
    string? DeviceDescription,
    string? MaskedIpAddress) : IEmailNotificationPayload
{
    public Dictionary<string, string> ToDictionary(string language) =>
        new(StringComparer.Ordinal)
        {
            ["FirstName"] = FirstName?.Trim() ?? string.Empty,
            ["SignedInAtUtc"] = EmailValueFormatter.FormatDateTime(SignedInAtUtc, language),
            ["SignInMethod"] = DescribeMethod(SignInMethod, language) ?? string.Empty,
            ["DeviceDescription"] = DeviceDescription ?? string.Empty,
            ["MaskedIpAddress"] = MaskedIpAddress ?? string.Empty
        };

    private static string? DescribeMethod(string? method, string language)
    {
        var french = language.StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase);
        return method switch
        {
            UserSignInMethods.Password => french ? "Mot de passe" : "Password",
            UserSignInMethods.TwoFactor => french ? "Authentification à deux facteurs" : "Two-factor authentication",
            UserSignInMethods.Passkey => french ? "Clé d’accès" : "Passkey",
            UserSignInMethods.Google => "Google",
            UserSignInMethods.EmailConfirmation => french ? "Code de confirmation d’e-mail" : "Email confirmation code",
            _ => null
        };
    }
}
