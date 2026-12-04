using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using System.Net;
using System.Text.RegularExpressions;

namespace BackendProjectTemplate.Infrastructure.Notifications;

/// <summary>
/// Supports <c>{{:Key:}}</c> text, <c>{{:url:Key:}}</c> trusted backend URLs, non-nesting
/// <c>{{?Key}}...{{/Key}}</c> and <c>{{^Key}}...{{/Key}}</c> blocks, and the base template's single
/// <c>{{:BodyHtml:}}</c> marker.
/// </summary>
internal static partial class EmailTemplateRenderer
{
    private const string BodyMarker = "{{:BodyHtml:}}";

    public static EmailTemplateRenderResult Render(
        NotificationType notificationType,
        string subjectTemplate,
        string preheaderTemplate,
        string bodyTemplate,
        string baseTemplate,
        IReadOnlyDictionary<string, string> payloadValues,
        EmailTrustedValues trustedValues,
        string language)
    {
        // Trusted keys always win, including empty ones, so a payload cannot supply a backend-owned value.
        var values = new Dictionary<string, string>(payloadValues, StringComparer.Ordinal);
        foreach (var (key, value) in trustedValues.Text.Concat(trustedValues.Urls))
        {
            values[key] = value;
        }

        values.Remove("BodyHtml");
        values["LanguageCode"] = language;

        var subject = RenderText(subjectTemplate, values, notificationType, "subject");
        var preheader = RenderText(preheaderTemplate, values, notificationType, "preheader");
        var body = RenderHtml(bodyTemplate, values, trustedValues.Urls, notificationType, "body");

        values["Subject"] = subject;
        values["Preheader"] = preheader;

        // The rendered body is inserted once at the marker and never evaluated again.
        var markerIndex = baseTemplate.IndexOf(BodyMarker, StringComparison.Ordinal);
        if (markerIndex < 0 || baseTemplate.IndexOf(BodyMarker, markerIndex + 1, StringComparison.Ordinal) >= 0)
        {
            throw ConfigurationError(notificationType, "base", $"must contain '{BodyMarker}' exactly once");
        }

        var html =
            RenderHtml(baseTemplate[..markerIndex], values, trustedValues.Urls, notificationType, "base") +
            body +
            RenderHtml(baseTemplate[(markerIndex + BodyMarker.Length)..], values, trustedValues.Urls, notificationType, "base");

        return new EmailTemplateRenderResult(subject, html);
    }

    private static string RenderText(
        string template,
        IReadOnlyDictionary<string, string> values,
        NotificationType notificationType,
        string part)
    {
        var rendered = Substitute(template, values, notificationType, part, (isUrl, key) => isUrl
            ? throw ConfigurationError(notificationType, part, $"cannot use URL placeholder '{key}'")
            : RequiredValue(values, key, notificationType, part));

        return rendered.Contains('\r') || rendered.Contains('\n')
            ? throw ConfigurationError(notificationType, part, "renders a carriage return or line feed")
            : rendered;
    }

    private static string RenderHtml(
        string template,
        IReadOnlyDictionary<string, string> values,
        IReadOnlyDictionary<string, string> trustedUrls,
        NotificationType notificationType,
        string part) =>
        Substitute(template, values, notificationType, part, (isUrl, key) => WebUtility.HtmlEncode(isUrl
            ? RequiredValue(trustedUrls, key, notificationType, part)
            : RequiredValue(values, key, notificationType, part)));

    // Blocks are resolved against the template first, then every placeholder is replaced in a single pass,
    // so text that comes from values is never evaluated as template syntax.
    private static string Substitute(
        string template,
        IReadOnlyDictionary<string, string> values,
        NotificationType notificationType,
        string part,
        Func<bool, string, string> replace)
    {
        var withBlocks = BlockRegex().Replace(template, block =>
            HasValue(values, block.Groups["key"].Value) == (block.Groups["op"].Value == "?")
                ? block.Groups["content"].Value
                : string.Empty);

        if (TokenFragmentRegex().IsMatch(PlaceholderRegex().Replace(withBlocks, string.Empty)))
        {
            throw ConfigurationError(notificationType, part, "contains a malformed placeholder or block");
        }

        return PlaceholderRegex().Replace(
            withBlocks,
            placeholder => replace(placeholder.Groups["url"].Success, placeholder.Groups["key"].Value));
    }

    private static bool HasValue(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value);

    private static string RequiredValue(
        IReadOnlyDictionary<string, string> values,
        string key,
        NotificationType notificationType,
        string part) =>
        HasValue(values, key)
            ? values[key]
            : throw ConfigurationError(notificationType, part, $"requires value '{key}'");

    private static NotificationConfigurationException ConfigurationError(
        NotificationType notificationType,
        string part,
        string detail) =>
        new($"The email {part} template for notification type '{notificationType}' {detail}.");

    [GeneratedRegex(@"\{\{(?<op>[?^])(?<key>[A-Za-z0-9_]+)\}\}(?<content>.*?)\{\{/\k<key>\}\}", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex BlockRegex();

    [GeneratedRegex(@"\{\{:(?:(?<url>url):)?(?<key>[A-Za-z0-9_]+):\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\{\{[:?^/]|:\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenFragmentRegex();
}
