using BackendProjectTemplate.Contracts.Commands.Notifications;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BackendProjectTemplate.Domain.Common.Messaging;

/// <summary>
/// Removes one-time secrets from an outbox payload once the message has been handed to the broker.
/// The broker copy is unaffected; only the retained database copy is redacted.
/// </summary>
public static class OutboxPayloadRedactor
{
    public const string RedactedValue = "***";

    private static readonly string SendNotificationCommandType = typeof(SendNotificationCommand).FullName!;

    public static string RedactAfterDispatch(string type, string payload)
    {
        if (!string.Equals(type, SendNotificationCommandType, StringComparison.Ordinal))
        {
            return payload;
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(payload);
        }
        catch (JsonException)
        {
            return payload;
        }

        if (root?["notificationContent"]?["content"] is not JsonObject content)
        {
            return payload;
        }

        var changed = false;
        foreach (var key in SensitiveNotificationContentKeys.All)
        {
            if (content.ContainsKey(key))
            {
                content[key] = RedactedValue;
                changed = true;
            }
        }

        return changed ? root.ToJsonString() : payload;
    }
}
