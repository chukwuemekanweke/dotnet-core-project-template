using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Localization;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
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
    IReadRepository<Stakeholder> stakeholderRepository,
    IRepository<EmailNotificationLog> emailNotificationLogRepository,
    IEnumerable<IEmailTransportProvider> transportProviders,
    IHostEnvironment hostEnvironment,
    IOptions<EmailNotificationsOptions> options,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<EmailNotificationDispatcher>? logger = null,
    ICustomTelemetryContext? telemetry = null,
    IRepository<ExportRequest>? exportRepository = null,
    IAppUserRepository? appUserRepository = null,
    IUserPermissionService? permissionService = null) : IEmailNotificationService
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

        if (IsPastDeadline(command))
        {
            await SuppressExpiredAsync(emailNotificationLog, command, cancellationToken);
            return null;
        }

        var exportSuppression = await GetExportSuppressionReasonAsync(command, content, cancellationToken);
        if (exportSuppression is { } suppressionReason)
        {
            await SuppressAsync(emailNotificationLog, command, suppressionReason, cancellationToken);
            return null;
        }

        // Preferences are read at delivery time, so an opt-out recorded after the message was queued still applies.
        if (NotificationPolicy.IsOptional(command.NotificationType) &&
            await IsOptedOutAsync(command, cancellationToken))
        {
            await SuppressAsync(emailNotificationLog, command, EmailNotificationSuppressionReason.OptedOut, cancellationToken);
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

            var templateSet = await ResolveTemplateSetAsync(command.TenantId, cancellationToken);
            var resolvedTemplate = await ResolveTemplateAsync(
                notificationsOptions,
                templateSet,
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

            var rendered = EmailTemplateRenderer.Render(
                command.NotificationType,
                resolvedTemplate.Template.Subject,
                resolvedTemplate.Template.Preheader,
                resolvedTemplate.BodyTemplate,
                resolvedTemplate.BaseTemplate,
                content.Content,
                EmailPortalLinkResolver.Resolve(
                    notificationsOptions,
                    includePreferencesLink: NotificationPolicy.IsOptional(command.NotificationType),
                    exportId: ResolveExportId(command.NotificationType, content.Content)),
                resolvedTemplate.Template.Language);

            emailNotificationLog.SetRenderedLanguage(resolvedTemplate.Template.Language);

            // Final check before the first transport attempt; the transport repeats it before every retry.
            if (IsPastDeadline(command))
            {
                await SuppressExpiredAsync(emailNotificationLog, command, cancellationToken);
                return null;
            }

            var deliveryMessage = new EmailDeliveryMessage(
                notificationsOptions.FromAddress,
                notificationsOptions.FromName,
                content.To,
                rendered.Subject,
                rendered.HtmlBody,
                content.Cc,
                content.Bcc,
                command.DeliverBeforeUtc);
            transportStarted = true;
            var sendResult = await transportProvider.SendAsync(deliveryMessage, cancellationToken);

            if (sendResult.ProviderMessageId is not { } providerMessageId)
            {
                await SuppressExpiredAsync(emailNotificationLog, command, cancellationToken);
                return null;
            }

            emailNotificationLog.MarkSent(providerMessageId, timeProvider.GetUtcNow());
            emailNotificationLogRepository.Update(emailNotificationLog);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new EmailNotificationSendResult(provider.ProviderKey, providerMessageId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown or caller cancellation is not a delivery failure; the message is redelivered.
            throw;
        }
        catch (Exception ex)
        {
            var (category, safeReason) = ex switch
            {
                NotificationConfigurationException => (EmailNotificationFailureCategory.Configuration, ex.Message),
                EmailDeliveryRejectedException => (EmailNotificationFailureCategory.Transport, ex.Message),
                _ when transportStarted => (EmailNotificationFailureCategory.Transport, "Email transport failed after retries."),
                _ => (EmailNotificationFailureCategory.Unexpected, "Unexpected email notification failure.")
            };
            logger?.Log(
                category == EmailNotificationFailureCategory.Configuration ? LogLevel.Critical : LogLevel.Error,
                ex is EmailDeliveryRejectedException ? null : ex,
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

    private bool IsPastDeadline(SendNotificationCommand command) =>
        command.DeliverBeforeUtc is { } deliverBeforeUtc && timeProvider.GetUtcNow() >= deliverBeforeUtc;

    private async Task<EmailNotificationSuppressionReason?> GetExportSuppressionReasonAsync(
        SendNotificationCommand command,
        EmailNotificationContent content,
        CancellationToken cancellationToken)
    {
        if (command.NotificationType != NotificationType.ExportReady)
        {
            return null;
        }

        if (exportRepository is null || appUserRepository is null || permissionService is null ||
            ResolveExportId(command.NotificationType, content.Content) is not { } exportId)
        {
            throw new NotificationConfigurationException("Export notification authorization is not configured.");
        }

        var export = await exportRepository.GetByIdAsync(exportId, cancellationToken);
        if (export is null || export.Status != ExportStatus.Completed || export.ExpiresAtUtc <= timeProvider.GetUtcNow())
        {
            return EmailNotificationSuppressionReason.ExportUnavailable;
        }

        if (!await permissionService.HasPermissionAsync(export.RequestedByUserId, ApplicationPermissions.Audit.Export, cancellationToken))
        {
            return EmailNotificationSuppressionReason.AuthorizationRevoked;
        }

        var user = await appUserRepository.GetByIdAsync(export.RequestedByUserId, cancellationToken);
        return user is null || user.IsDeleted || user.IsAdministrativelyLocked || !user.EmailConfirmed ||
            !string.Equals(user.Email, export.RecipientEmail, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(content.To, export.RecipientEmail, StringComparison.OrdinalIgnoreCase)
                ? EmailNotificationSuppressionReason.RecipientChanged
                : null;
    }

    private Task SuppressExpiredAsync(
        EmailNotificationLog emailNotificationLog,
        SendNotificationCommand command,
        CancellationToken cancellationToken) =>
        SuppressAsync(emailNotificationLog, command, EmailNotificationSuppressionReason.Expired, cancellationToken);

    private async Task<bool> IsOptedOutAsync(SendNotificationCommand command, CancellationToken cancellationToken)
    {
        if (command.StakeholderId is not { } stakeholderId)
        {
            return false;
        }

        var stakeholder = await stakeholderRepository.GetByIdAsync(stakeholderId, cancellationToken);
        return stakeholder is not null &&
               stakeholder.TenantId == command.TenantId &&
               !stakeholder.BillingReminderEmailsEnabled;
    }

    private async Task SuppressAsync(
        EmailNotificationLog emailNotificationLog,
        SendNotificationCommand command,
        EmailNotificationSuppressionReason reason,
        CancellationToken cancellationToken)
    {
        emailNotificationLog.MarkSuppressed(reason, timeProvider.GetUtcNow());
        emailNotificationLogRepository.Update(emailNotificationLog);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger?.LogInformation(
            "Suppressed email notification for message {MessageId} and type {NotificationType}: {SuppressionReason}.",
            command.MessageId,
            command.NotificationType,
            reason);
        telemetry?.AddCustomEvent(
            DomainObservability.EventNames.Notifications.EmailSuppressed,
            new Dictionary<string, string>
            {
                [DomainObservability.PropertyNames.Common.MessageId] = command.MessageId.ToString(),
                [DomainObservability.PropertyNames.Notifications.NotificationType] = command.NotificationType.ToString(),
                [DomainObservability.PropertyNames.Notifications.SuppressionReason] = reason.ToString()
            });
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

    /// <summary>
    /// Picks the tenant's template set (its brand key). Files missing from that set fall back to the
    /// <see cref="EmailNotificationsOptions.DefaultTemplateSet"/> set, file by file.
    /// </summary>
    private async Task<string> ResolveTemplateSetAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FirstOrDefaultAsync(new TenantByIdSpecification(tenantId), cancellationToken);
        if (tenant is null && tenantId != Guid.Empty)
        {
            tenant = await tenantRepository.FirstOrDefaultAsync(new TenantByIdSpecification(Guid.Empty), cancellationToken);
        }

        return tenant is not null && IsSafeTemplateSetName(tenant.BrandKey)
            ? tenant.BrandKey
            : EmailNotificationsOptions.DefaultTemplateSet;
    }

    // The brand key becomes a directory name, so it must be a single plain path segment.
    private static bool IsSafeTemplateSetName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name is not "." and not ".." &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        name.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) < 0;

    private async Task<ResolvedEmailTemplate> ResolveTemplateAsync(
        EmailNotificationsOptions notificationsOptions,
        string templateSet,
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
                        templateSet,
                        template.Language,
                        template.TemplateFileName,
                        notificationType),
                    ReadTemplateFile(
                        notificationsOptions,
                        templateSet,
                        template.Language,
                        notificationsOptions.BaseTemplateFileName,
                        "base template",
                        notificationType));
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

    private static Guid? ResolveExportId(
        NotificationType notificationType,
        IReadOnlyDictionary<string, string> content) =>
        notificationType == NotificationType.ExportReady &&
        content.TryGetValue("ExportId", out var value) &&
        Guid.TryParse(value, out var exportId)
            ? exportId
            : null;

    private string LoadNotificationTemplate(
        EmailNotificationsOptions notificationsOptions,
        string templateSet,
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
        return ReadTemplateFile(notificationsOptions, templateSet, language, relativePath, "notification body", notificationType);
    }

    private string ReadTemplateFile(
        EmailNotificationsOptions notificationsOptions,
        string templateSet,
        string language,
        string relativePath,
        string templateKind,
        NotificationType notificationType)
    {
        var templateSetsRootPath = Path.IsPathRooted(notificationsOptions.TemplateSetsRootPath)
            ? notificationsOptions.TemplateSetsRootPath
            : Path.GetFullPath(Path.Combine(hostEnvironment.ContentRootPath, notificationsOptions.TemplateSetsRootPath));

        var templatePath = Path.Combine(templateSetsRootPath, templateSet, language, relativePath);
        if (File.Exists(templatePath))
        {
            return File.ReadAllText(templatePath);
        }

        var defaultTemplatePath = Path.Combine(
            templateSetsRootPath,
            EmailNotificationsOptions.DefaultTemplateSet,
            language,
            relativePath);

        return File.Exists(defaultTemplatePath)
            ? File.ReadAllText(defaultTemplatePath)
            : throw new NotificationConfigurationException(
                $"No {templateKind} file was found for template set '{templateSet}' or '{EmailNotificationsOptions.DefaultTemplateSet}', " +
                $"language '{language}' and notification type '{notificationType}'.");
    }

    private sealed record ResolvedEmailTemplate(
        EmailNotificationTemplate Template,
        string BodyTemplate,
        string BaseTemplate);
}
