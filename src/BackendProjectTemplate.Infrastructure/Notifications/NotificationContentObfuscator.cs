namespace BackendProjectTemplate.Infrastructure.Notifications;

internal static class NotificationContentObfuscator
{
    public static Dictionary<string, string> Obfuscate(Dictionary<string, string> content)
    {
        return content.ToDictionary(
            pair => pair.Key,
            _ => "***");
    }
}
