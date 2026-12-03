using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Notifications;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BackendProjectTemplate.Infrastructure.Notifications;

internal static partial class EmailTemplateRenderer
{
    private static readonly Regex ConditionalPattern = ConditionalRegex();
    private static readonly Regex ConditionalFragmentPattern = ConditionalFragmentRegex();
    private static readonly Regex PlaceholderPattern = PlaceholderRegex();
    private static readonly Regex PlaceholderFragmentPattern = PlaceholderFragmentRegex();
    private static readonly Regex HeadPattern = HeadRegex();
    private static readonly Regex LinkPattern = LinkRegex();
    private static readonly Regex LineBreakPattern = LineBreakRegex();
    private static readonly Regex TagPattern = TagRegex();
    private static readonly Regex ExcessBlankLinesPattern = ExcessBlankLinesRegex();

    public static EmailTemplateRenderResult Render(
        NotificationType notificationType,
        string subjectTemplate,
        string preheaderTemplate,
        string bodyTemplate,
        string baseTemplate,
        IReadOnlyDictionary<string, string> payloadValues,
        EmailPortalLinks portalLinks,
        string language)
    {
        var replacements = new Dictionary<string, string>(payloadValues, StringComparer.Ordinal);
        foreach (var (key, value) in portalLinks.Values)
        {
            replacements[key] = value;
        }
        replacements["LanguageCode"] = language;

        var subject = RenderSubject(subjectTemplate, replacements, notificationType);
        var preheader = RenderSubject(preheaderTemplate, replacements, notificationType);
        var renderedBody = RenderHtml(
            bodyTemplate,
            replacements,
            portalLinks.AllowedUrls,
            notificationType,
            "body");

        replacements["Subject"] = subject;
        replacements["Preheader"] = preheader;
        replacements["BodyHtml"] = renderedBody;

        var htmlBody = RenderHtml(
            baseTemplate,
            replacements,
            portalLinks.AllowedUrls,
            notificationType,
            "base template",
            allowRawBody: true);
        var textBody = $"{subject}{Environment.NewLine}{Environment.NewLine}{ConvertHtmlToText(htmlBody)}".Trim();
        var templateVersion = ComputeVersion(subjectTemplate, preheaderTemplate, bodyTemplate, baseTemplate);

        return new EmailTemplateRenderResult(subject, htmlBody, textBody, templateVersion);
    }

    private static string RenderSubject(
        string template,
        IReadOnlyDictionary<string, string> replacements,
        NotificationType notificationType)
    {
        if (ContainsHeaderBreak(template))
        {
            throw ConfigurationError(notificationType, "subject", "contains a carriage return or line feed");
        }

        var conditioned = RenderConditionals(template, replacements, notificationType, "subject");
        EnsureNoMalformedTokens(conditioned, notificationType, "subject");
        var rendered = PlaceholderPattern.Replace(conditioned, match =>
        {
            var kind = match.Groups["kind"].Value;
            var key = match.Groups["key"].Value;
            if (kind is not ("" or "text"))
            {
                throw ConfigurationError(notificationType, "subject", $"uses unsupported placeholder kind '{kind}'");
            }

            return GetRequiredValue(replacements, key, notificationType, "subject");
        });

        if (ContainsHeaderBreak(rendered))
        {
            throw ConfigurationError(notificationType, "subject", "renders a carriage return or line feed");
        }

        return rendered;
    }

    private static string RenderHtml(
        string template,
        IReadOnlyDictionary<string, string> replacements,
        IReadOnlySet<string> allowedUrls,
        NotificationType notificationType,
        string templatePart,
        bool allowRawBody = false)
    {
        var conditioned = RenderConditionals(template, replacements, notificationType, templatePart);
        EnsureNoMalformedTokens(conditioned, notificationType, templatePart);
        return PlaceholderPattern.Replace(conditioned, match =>
        {
            var kind = match.Groups["kind"].Value;
            var key = match.Groups["key"].Value;
            var value = GetRequiredValue(replacements, key, notificationType, templatePart);

            return kind switch
            {
                "" or "text" => WebUtility.HtmlEncode(value),
                "url" => WebUtility.HtmlEncode(ValidateUrl(value, allowedUrls, notificationType, key)),
                "mailto" => WebUtility.HtmlEncode(CreateMailTo(value, notificationType, key)),
                "raw" when allowRawBody && key == "BodyHtml" => value,
                "raw" => throw ConfigurationError(notificationType, templatePart, "contains an untrusted raw HTML placeholder"),
                _ => throw ConfigurationError(notificationType, templatePart, $"uses unsupported placeholder kind '{kind}'")
            };
        });
    }

    private static string RenderConditionals(
        string template,
        IReadOnlyDictionary<string, string> replacements,
        NotificationType notificationType,
        string templatePart)
    {
        var rendered = template;
        while (ConditionalPattern.IsMatch(rendered))
        {
            rendered = ConditionalPattern.Replace(rendered, match =>
            {
                var startKey = match.Groups["key"].Value;
                var endKey = match.Groups["endKey"].Value;
                if (!string.Equals(startKey, endKey, StringComparison.Ordinal))
                {
                    throw ConfigurationError(notificationType, templatePart, $"contains mismatched optional block '{startKey}'/'{endKey}'");
                }

                var hasValue = replacements.TryGetValue(startKey, out var value) && !string.IsNullOrWhiteSpace(value);
                var includeWhenPresent = match.Groups["op"].Value == "?";
                return hasValue == includeWhenPresent
                    ? match.Groups["content"].Value
                    : string.Empty;
            });
        }

        if (ConditionalFragmentPattern.IsMatch(rendered))
        {
            throw ConfigurationError(notificationType, templatePart, "contains a malformed optional block");
        }

        return rendered;
    }

    private static string GetRequiredValue(
        IReadOnlyDictionary<string, string> replacements,
        string key,
        NotificationType notificationType,
        string templatePart) =>
        replacements.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : throw ConfigurationError(notificationType, templatePart, $"requires replacement key '{key}'");

    private static string ValidateUrl(
        string value,
        IReadOnlySet<string> allowedUrls,
        NotificationType notificationType,
        string key)
    {
        // Loopback http is only reachable when configuration validation allowed it for Development.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !allowedUrls.Contains(uri.AbsoluteUri))
        {
            throw ConfigurationError(notificationType, "body", $"contains unsafe or non-allowlisted URL key '{key}'");
        }

        return uri.AbsoluteUri;
    }

    private static string CreateMailTo(string value, NotificationType notificationType, string key)
    {
        try
        {
            return $"mailto:{new MailAddress(value).Address}";
        }
        catch (FormatException)
        {
            throw ConfigurationError(notificationType, "base template", $"contains invalid email key '{key}'");
        }
    }

    private static string ConvertHtmlToText(string html)
    {
        var text = HeadPattern.Replace(html, string.Empty);
        text = LinkPattern.Replace(text, match =>
        {
            var label = TagPattern.Replace(match.Groups["label"].Value, string.Empty).Trim();
            var url = WebUtility.HtmlDecode(match.Groups["url"].Value);
            return string.IsNullOrWhiteSpace(label) ? url : $"{label} ({url})";
        });
        text = LineBreakPattern.Replace(text, Environment.NewLine);
        text = TagPattern.Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        text = string.Join(
            Environment.NewLine,
            text.Split(["\r\n", "\n"], StringSplitOptions.None).Select(line => line.Trim()));
        return ExcessBlankLinesPattern.Replace(text, $"{Environment.NewLine}{Environment.NewLine}").Trim();
    }

    private static string ComputeVersion(params string[] templates)
    {
        var bytes = Encoding.UTF8.GetBytes(string.Join("\n--template-boundary--\n", templates));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    // Checks the template rather than the output so payload values containing token-like text cannot fail delivery.
    private static void EnsureNoMalformedTokens(string template, NotificationType notificationType, string templatePart)
    {
        if (PlaceholderFragmentPattern.IsMatch(PlaceholderPattern.Replace(template, string.Empty)))
        {
            throw ConfigurationError(
                notificationType,
                templatePart,
                "contains a malformed placeholder token; expected '{{:Key:}}' or '{{:url:Key:}}'");
        }
    }

    private static bool ContainsHeaderBreak(string value) => value.Contains('\r') || value.Contains('\n');

    private static NotificationConfigurationException ConfigurationError(
        NotificationType notificationType,
        string templatePart,
        string detail) =>
        new($"The email {templatePart} template for notification type '{notificationType}' {detail}.");

    // {{?Key}}...{{/Key}} renders when Key has a value; {{^Key}}...{{/Key}} renders when it does not. Blocks do not nest.
    [GeneratedRegex(@"\{\{(?<op>[?^])(?<key>[A-Za-z0-9_]+)\}\}(?<content>.*?)\{\{/(?<endKey>[A-Za-z0-9_]+)\}\}", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ConditionalRegex();

    [GeneratedRegex(@"\{\{[?^]|\{\{/", RegexOptions.CultureInvariant)]
    private static partial Regex ConditionalFragmentRegex();

    [GeneratedRegex(@"\{\{:(?:(?<kind>[a-z]+):)?(?<key>[A-Za-z0-9_]+):\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\{\{:|:\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderFragmentRegex();

    [GeneratedRegex(@"<head\b[^>]*>.*?</head>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex HeadRegex();

    [GeneratedRegex("<a\\b[^>]*href=[\\\"'](?<url>[^\\\"']+)[\\\"'][^>]*>(?<label>.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"<(?:br\s*/?|/p|/div|/h[1-6]|/tr|/table|/li)>\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineBreakRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"(?:\r?\n\s*){3,}", RegexOptions.CultureInvariant)]
    private static partial Regex ExcessBlankLinesRegex();
}
