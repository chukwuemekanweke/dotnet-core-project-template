using BackendProjectTemplate.Domain.Authentication.Services;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Domain.Common.Formatting;

public static class DeviceDescriptionFormatter
{
    /// <summary>Returns "Chrome on macOS" style text, or null when nothing was recognised.</summary>
    public static string? Describe(UserAgentInfo userAgent, string language)
    {
        var browser = Normalize(userAgent.BrowserName);
        var platform = Normalize(userAgent.DevicePlatform);
        var separator = IsFrench(language) ? " sur " : " on ";

        return (browser, platform) switch
        {
            (not null, not null) => $"{browser}{separator}{platform}",
            (not null, null) => browser,
            (null, not null) => platform,
            _ => null
        };
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsFrench(string language) =>
        language.Trim().StartsWith(SupportedLanguages.French, StringComparison.OrdinalIgnoreCase);
}
