namespace BackendProjectTemplate.Consumer.Notifications.Payloads;

internal interface IEmailNotificationPayload
{
    Dictionary<string, string> ToDictionary(string language);
}
