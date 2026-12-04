using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.Common.Localization;

namespace BackendProjectTemplate.Domain.Notifications.Entities;

public sealed class EmailNotificationTemplate : Entity, IAggregateRoot
{
    private EmailNotificationTemplate()
    {
    }

    private EmailNotificationTemplate(
        NotificationType notificationType,
        string language,
        string description,
        string subject,
        string preheader,
        string templateFileName)
    {
        NotificationType = notificationType;
        Language = SupportedLanguages.Normalize(language);
        Description = description.Trim();
        Subject = subject.Trim();
        Preheader = preheader.Trim();
        TemplateFileName = templateFileName.Trim();
    }

    public NotificationType NotificationType { get; private set; }
    public string Language { get; private set; } = SupportedLanguages.Default;
    public string Description { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Preheader { get; private set; } = string.Empty;
    public string TemplateFileName { get; private set; } = string.Empty;

    public static EmailNotificationTemplate Create(
        NotificationType notificationType,
        string description,
        string subject,
        string templateFileName) =>
        new(notificationType, SupportedLanguages.Default, description, subject, subject, templateFileName);

    public static EmailNotificationTemplate Create(
        NotificationType notificationType,
        string language,
        string description,
        string subject,
        string templateFileName) =>
        new(notificationType, language, description, subject, subject, templateFileName);

    public static EmailNotificationTemplate Create(
        NotificationType notificationType,
        string language,
        string description,
        string subject,
        string preheader,
        string templateFileName) =>
        new(notificationType, language, description, subject, preheader, templateFileName);
}
