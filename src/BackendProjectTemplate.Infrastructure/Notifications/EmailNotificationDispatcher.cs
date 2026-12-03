using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Localization;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Notifications.Entities;
using BackendProjectTemplate.Domain.Notifications.Specifications;
using BackendProjectTemplate.Domain.Providers.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Specifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DomainObservability = BackendProjectTemplate.Domain.Common.Observability.Observability;

namespace BackendProjectTemplate.Infrastructure.Notifications;

internal sealed class EmailNotificationDispatcher(
    IReadRepository<Provider> providerRepository,
    IReadRepository<EmailNotificationTemplate> emailNotificationTemplateRepository,
    IReadRepository<Tenant> tenantRepository,
    IRepository<EmailNotificationLog> emailNotificationLogRepository,
    IEnumerable<IEmailTransportProvider> transportProviders,
    IHostEnvironment hostEnvironment,
    IOptions<EmailNotificationsOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<EmailNotificationDispatcher>? logger = null,
    ICustomTelemetryContext? telemetry = null) : IEmailNotificationService
{
    public async Task<EmailNotificationSendResult?> SendAsync(SendNotificationCommand command, CancellationToken cancellationToken)
    {
        var notificationsOptions = options.Value;

        if (command.NotificationContent is not EmailNotificationContent content)
        {
            throw new NotificationConfigurationException(
                $"Notification content '{command.NotificationContent.GetType().Name}' is not valid for email delivery.");
        }

        var emailNotificationLog = await emailNotificationLogRepository.FirstOrDefaultAsync(
            new EmailNotificationLogByMessageIdSpecification(command.MessageId),
            cancellationToken);

        if (emailNotificationLog?.SentAtUtc is not null || emailNotificationLog?.IsSuppressed == true)
        {
            logger?.LogWarning(
                "Skipping email notification for message {MessageId} because it has already been sent or suppressed.",
                command.MessageId);

            return null;
        }

        if (emailNotificationLog is null)
        {
            emailNotificationLog = EmailNotificationLog.Create(
                command.MessageId,
                command.TenantId,
                command.CountryId,
                command.NotificationType,
                ResolveLanguageCandidates(command.Language)[0],
                NotificationContentObfuscator.Obfuscate(content.Content),
                EmailRecipientObfuscator.Obfuscate(content.To),
                EmailRecipientObfuscator.Obfuscate(content.Cc),
                EmailRecipientObfuscator.Obfuscate(content.Bcc),
                timeProvider.GetUtcNow());

            await emailNotificationLogRepository.AddAsync(emailNotificationLog, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var utcNow = timeProvider.GetUtcNow();
        if (command.DeliverBeforeUtc is { } deliverBeforeUtc && utcNow >= deliverBeforeUtc)
        {
            emailNotificationLog.MarkSuppressed(EmailNotificationSuppressionReason.Expired, utcNow);
            emailNotificationLogRepository.Update(emailNotificationLog);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger?.LogWarning(
                "Suppressed email notification for message {MessageId} and type {NotificationType} because its delivery window has passed.",
                command.MessageId,
                command.NotificationType);
            telemetry?.AddCustomEvent(
                DomainObservability.EventNames.Notifications.EmailSuppressed,
                new Dictionary<string, string>
                {
                    [DomainObservability.PropertyNames.Common.MessageId] = command.MessageId.ToString(),
                    [DomainObservability.PropertyNames.Notifications.NotificationType] = command.NotificationType.ToString(),
                    [DomainObservability.PropertyNames.Notifications.SuppressionReason] = EmailNotificationSuppressionReason.Expired.ToString()
                });
            return null;
        }

        var transportStarted = false;
        try
        {
            var provider = await providerRepository.FirstOrDefaultAsync(
                new ActiveProviderByTypeSpecification(ProviderType.Email),
                cancellationToken);

            if (provider is null)
            {
                throw new NotificationConfigurationException("No active email provider is configured.");
            }

            var tenant = await tenantRepository.FirstOrDefaultAsync(
                new TenantByIdSpecification(command.TenantId),
                cancellationToken);

            if (tenant is null && command.TenantId != Guid.Empty)
            {
                tenant = await tenantRepository.FirstOrDefaultAsync(
                    new TenantByIdSpecification(Guid.Empty),
                    cancellationToken);
            }
            var brandKey = tenant?.BrandKey ?? notificationsOptions.DefaultBrandKey;
            var brand = notificationsOptions.ResolveBrand(brandKey);
            var resolvedBrandKey = notificationsOptions.Brands.ContainsKey(brandKey)
                ? brandKey
                : notificationsOptions.DefaultBrandKey;

            var resolvedTemplate = await ResolveTemplateAsync(
                notificationsOptions,
                brandKey,
                command.NotificationType,
                command.Language,
                cancellationToken);

            var transportProvider = transportProviders.SingleOrDefault(candidate =>
                string.Equals(candidate.ProviderKey, provider.ProviderKey, StringComparison.OrdinalIgnoreCase));

            if (transportProvider is null)
            {
                throw new NotificationConfigurationException(
                    $"No email transport implementation is registered for provider key '{provider.ProviderKey}'.");
            }

            var portalLinks = EmailPortalLinkResolver.Resolve(notificationsOptions, brand);
            var rendered = EmailTemplateRenderer.Render(
                command.NotificationType,
                resolvedTemplate.Template.Subject,
                resolvedTemplate.Template.Preheader,
                resolvedTemplate.BodyTemplate,
                resolvedTemplate.BaseTemplate,
                content.Content,
                portalLinks,
                resolvedTemplate.Template.Language);

            emailNotificationLog.MarkRendered(resolvedTemplate.Template.Language, resolvedBrandKey, rendered.TemplateVersion);

            var deliveryMessage = new EmailDeliveryMessage(
                notificationsOptions.FromAddress,
                notificationsOptions.FromName,
                content.To,
                rendered.Subject,
                rendered.HtmlBody,
                rendered.TextBody,
                content.Cc,
                content.Bcc);
            transportStarted = true;
            var sendResult = await transportProvider.SendAsync(deliveryMessage, cancellationToken);

            emailNotificationLog.MarkSent(sendResult.ProviderMessageId, timeProvider.GetUtcNow());
            emailNotificationLogRepository.Update(emailNotificationLog);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new EmailNotificationSendResult(provider.ProviderKey, sendResult.ProviderMessageId);
        }
        catch (NotificationConfigurationException ex)
        {
            logger?.LogCritical(
                ex,
                "Email notification configuration failure for message {MessageId} and type {NotificationType}.",
                command.MessageId,
                command.NotificationType);
            emailNotificationLog.MarkFailed(EmailNotificationFailureCategory.Configuration, ex.Message);
            TrackFailure(command, EmailNotificationFailureCategory.Configuration);
            emailNotificationLogRepository.Update(emailNotificationLog);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw;
        }
        catch (Exception ex)
        {
            var category = transportStarted
                ? EmailNotificationFailureCategory.Transport
                : EmailNotificationFailureCategory.Unexpected;
            var safeReason = transportStarted
                ? "Email transport failed after retries."
                : "Unexpected email notification failure.";
            logger?.LogError(
                ex,
                "Email notification processing failed for message {MessageId}, type {NotificationType}, and category {FailureCategory}.",
                command.MessageId,
                command.NotificationType,
                category);
            emailNotificationLog.MarkFailed(category, safeReason);
            TrackFailure(command, category);
            emailNotificationLogRepository.Update(emailNotificationLog);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw;
        }
    }

    // Labels are limited to bounded, non-personal values; recipients and payload values are never included.
    private void TrackFailure(SendNotificationCommand command, EmailNotificationFailureCategory category) =>
        telemetry?.AddCustomEvent(
            DomainObservability.EventNames.Notifications.EmailFailed,
            new Dictionary<string, string>
            {
                [DomainObservability.PropertyNames.Common.MessageId] = command.MessageId.ToString(),
                [DomainObservability.PropertyNames.Notifications.NotificationType] = command.NotificationType.ToString(),
                [DomainObservability.PropertyNames.Notifications.FailureCategory] = category.ToString()
            });

    private async Task<ResolvedEmailTemplate> ResolveTemplateAsync(
        EmailNotificationsOptions notificationsOptions,
        string brandKey,
        NotificationType notificationType,
        string requestedLanguage,
        CancellationToken cancellationToken)
    {
        NotificationConfigurationException? fileFailure = null;
        foreach (var language in ResolveLanguageCandidates(requestedLanguage))
        {
            var template = await emailNotificationTemplateRepository.FirstOrDefaultAsync(
                new EmailNotificationTemplateByNotificationTypeSpecification(notificationType, language),
                cancellationToken);
            if (template is null)
            {
                continue;
            }

            try
            {
                return new ResolvedEmailTemplate(
                    template,
                    LoadNotificationTemplate(
                        notificationsOptions,
                        brandKey,
                        template.Language,
                        template.TemplateFileName,
                        notificationType),
                    LoadBaseTemplate(notificationsOptions, brandKey, template.Language, notificationType));
            }
            catch (NotificationConfigurationException exception)
            {
                fileFailure = exception;
            }
        }

        throw fileFailure ?? new NotificationConfigurationException(
            $"No supported email template is configured for notification type '{notificationType}' and requested language '{requestedLanguage}'.");
    }

    private static IReadOnlyList<string> ResolveLanguageCandidates(string? requestedLanguage)
    {
        var normalized = requestedLanguage?.Trim().ToLowerInvariant();
        var preferred = normalized?.StartsWith(SupportedLanguages.French, StringComparison.Ordinal) == true
            ? SupportedLanguages.French
            : SupportedLanguages.English;

        return preferred == SupportedLanguages.Default
            ? [SupportedLanguages.Default]
            : [preferred, SupportedLanguages.Default];
    }

    private string LoadNotificationTemplate(
        EmailNotificationsOptions notificationsOptions,
        string brandKey,
        string language,
        string templateFileName,
        NotificationType notificationType)
    {
        if (templateFileName.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0)
        {
            throw new NotificationConfigurationException(
                $"Template file name '{templateFileName}' for notification type '{notificationType}' is invalid.");
        }

        var relativePath = Path.Combine(notificationsOptions.NotificationTemplatesFolder, templateFileName);
        return ReadTemplateFile(notificationsOptions, brandKey, language, relativePath, "notification body", notificationType);
    }

    private string LoadBaseTemplate(
        EmailNotificationsOptions notificationsOptions,
        string brandKey,
        string language,
        NotificationType notificationType) =>
        ReadTemplateFile(
            notificationsOptions,
            brandKey,
            language,
            notificationsOptions.BaseTemplateFileName,
            "base template",
            notificationType);

    private string ReadTemplateFile(
        EmailNotificationsOptions notificationsOptions,
        string brandKey,
        string language,
        string relativePath,
        string templateKind,
        NotificationType notificationType)
    {
        try
        {
            EmailNotificationsOptions.ValidateBrandKey(brandKey);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw new NotificationConfigurationException($"Email brand key '{brandKey}' is invalid.");
        }

        var templateSetsRootPath = ResolveTemplateSetsRootPath(notificationsOptions.TemplateSetsRootPath);
        var templatePath = Path.Combine(templateSetsRootPath, brandKey, language, relativePath);

        if (File.Exists(templatePath))
        {
            return File.ReadAllText(templatePath);
        }

        var defaultTemplatePath = Path.Combine(
            templateSetsRootPath,
            notificationsOptions.DefaultBrandKey,
            language,
            relativePath);
        if (File.Exists(defaultTemplatePath))
        {
            return File.ReadAllText(defaultTemplatePath);
        }

        throw new NotificationConfigurationException(
            $"No {templateKind} file was found for brand '{brandKey}' or default brand '{notificationsOptions.DefaultBrandKey}', language '{language}', and notification type '{notificationType}'.");
    }

    private string ResolveTemplateSetsRootPath(string configuredRootPath) =>
        Path.IsPathRooted(configuredRootPath)
            ? configuredRootPath
            : Path.GetFullPath(Path.Combine(hostEnvironment.ContentRootPath, configuredRootPath));

    private sealed record ResolvedEmailTemplate(
        EmailNotificationTemplate Template,
        string BodyTemplate,
        string BaseTemplate);
}
