using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Authentication.Persistence;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Authorization;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Microsoft.Extensions.Options;
using System.Globalization;

namespace BackendProjectTemplate.Consumer.Exports;

public sealed class GenerateExportHandler(
    IEnumerable<IExportGenerator> generators,
    IRepository<ExportRequest> exportRepository,
    IRepository<Stakeholder> stakeholderRepository,
    IAppUserRepository appUserRepository,
    IUserPermissionService permissionService,
    IObjectStorageService objectStorageService,
    ICommandSender commandSender,
    IOptions<ExportOptions> options,
    ICustomTelemetryContext customTelemetryContext,
    ICurrentActorAccessor currentActorAccessor,
    IMessageContext messageContext,
    IRepository<MessageInbox> messageInboxRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<GenerateExportHandler> logger)
    : BaseMessageHandler<GenerateExportCommand>(
        customTelemetryContext, currentActorAccessor, messageContext, messageInboxRepository,
        unitOfWork, timeProvider, logger)
{
    protected override async Task HandleAsyncInternal(GenerateExportCommand message, CancellationToken cancellationToken)
    {
        var export = await exportRepository.GetByIdAsync(message.ExportRequestId, cancellationToken);
        if (export is null || export.Status is ExportStatus.Completed or ExportStatus.Expired or ExportStatus.Failed)
        {
            return;
        }

        var configuredOptions = options.Value;
        configuredOptions.Validate();
        Guid processingToken;
        try
        {
            processingToken = export.Claim(Clock.GetUtcNow(), TimeSpan.FromMinutes(configuredOptions.ProcessingLeaseMinutes));
        }
        catch (InvalidOperationException) when (export.Status == ExportStatus.Processing)
        {
            return;
        }

        exportRepository.Update(export);
        await UnitOfWork.SaveChangesAsync(cancellationToken);
        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Exports.GenerationStarted,
            new Dictionary<string, string>
            {
                [Observability.PropertyNames.Exports.ExportType] = export.ExportType.ToString(),
                [Observability.PropertyNames.Exports.Status] = ExportStatus.Processing.ToString()
            });

        if (!await IsRequesterStillAuthorizedAsync(export, cancellationToken))
        {
            export.Fail(processingToken, "authorization_revoked", Clock.GetUtcNow());
            exportRepository.Update(export);
            await UnitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        var generator = generators.SingleOrDefault(candidate => candidate.ExportType == export.ExportType);
        if (generator is null)
        {
            export.Fail(processingToken, "unsupported_export_type", Clock.GetUtcNow());
            exportRepository.Update(export);
            await UnitOfWork.SaveChangesAsync(cancellationToken);
            throw new CannotProcessMessageNonTransientException($"No export generator is registered for '{export.ExportType}'.");
        }
        var tempPath = Path.Combine(Path.GetTempPath(), $"export-{export.Id:N}-{processingToken:N}.tmp");
        string? objectKey = null;
        string? providerKey = null;
        try
        {
            ExportGenerationResult generated;
            await using (var tempFile = new FileStream(
                tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                generated = await generator.GenerateAsync(export, tempFile, cancellationToken);
                await tempFile.FlushAsync(cancellationToken);
                tempFile.Position = 0;
                objectKey = $"exports/administrative-audit/{export.Id:N}/{processingToken:N}{generated.FileExtension}";
                providerKey = await objectStorageService.GetActiveProviderKeyAsync(cancellationToken);
                await objectStorageService.UploadPrivateAsync(
                    new ObjectStorageUploadRequest(objectKey, tempFile, generated.ContentType),
                    providerKey,
                    cancellationToken);
            }

            var fileInfo = new FileInfo(tempPath);
            var fileName = string.Create(
                CultureInfo.InvariantCulture,
                $"administrative-audit-{Clock.GetUtcNow():yyyyMMdd'T'HHmmss'Z'}{generated.FileExtension}");
            export.Complete(
                processingToken, objectKey, providerKey!, fileName, generated.ContentType,
                fileInfo.Length, generated.RecordCount, Clock.GetUtcNow());
            exportRepository.Update(export);

            var stakeholder = await stakeholderRepository.GetByIdAsync(export.RequestedByStakeholderId, cancellationToken)
                ?? throw new InvalidOperationException("The export stakeholder no longer exists.");
            var notification = new SendNotificationCommand(
                stakeholder.TenantId,
                stakeholder.CountryId,
                NotificationType.ExportReady,
                NotificationMedium.Email,
                new EmailNotificationContent(export.RecipientEmail, BuildNotificationContent(export, stakeholder)))
            {
                StakeholderId = stakeholder.Id,
                Language = stakeholder.Language,
                DeliverBeforeUtc = export.ExpiresAtUtc,
                MessageId = NotificationMessageId.Derive(export.Id, NotificationType.ExportReady)
            };
            await commandSender.SendAsync(notification, cancellationToken);
            await UnitOfWork.SaveChangesAsync(cancellationToken);
            CustomTelemetryContext.AddCustomEvent(
                Observability.EventNames.Exports.GenerationCompleted,
                new Dictionary<string, string>
                {
                    [Observability.PropertyNames.Exports.ExportType] = export.ExportType.ToString(),
                    [Observability.PropertyNames.Exports.Status] = ExportStatus.Completed.ToString(),
                    [Observability.PropertyNames.Exports.RecordCount] = generated.RecordCount.ToString(CultureInfo.InvariantCulture),
                    [Observability.PropertyNames.Exports.FileSize] = fileInfo.Length.ToString(CultureInfo.InvariantCulture)
                });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ExportResourceLimitExceededException exception)
        {
            UnitOfWork.DiscardChanges();
            var current = await exportRepository.GetByIdAsync(message.ExportRequestId, cancellationToken);
            if (current?.Status == ExportStatus.Processing && current.ProcessingToken == processingToken)
            {
                current.Fail(processingToken, "resource_limit_exceeded", Clock.GetUtcNow());
                exportRepository.Update(current);
                await UnitOfWork.SaveChangesAsync(cancellationToken);
            }

            throw new CannotProcessMessageNonTransientException(exception.Message, exception);
        }
        catch
        {
            CustomTelemetryContext.AddCustomEvent(
                Observability.EventNames.Exports.GenerationFailed,
                new Dictionary<string, string>
                {
                    [Observability.PropertyNames.Exports.ExportType] = export.ExportType.ToString(),
                    [Observability.PropertyNames.Exports.Status] = ExportStatus.Pending.ToString(),
                    [Observability.PropertyNames.Exports.FailureCategory] = "generation"
                });
            UnitOfWork.DiscardChanges();
            var current = await exportRepository.GetByIdAsync(message.ExportRequestId, cancellationToken);
            if (current?.Status == ExportStatus.Processing && current.ProcessingToken == processingToken)
            {
                current.ReleaseForRetry(processingToken, "generation_failed");
                exportRepository.Update(current);
                await UnitOfWork.SaveChangesAsync(cancellationToken);
            }

            if (objectKey is not null)
            {
                await TryDeleteOrphanAsync(objectKey, cancellationToken);
            }

            throw;
        }
        finally
        {
            try
            {
                File.Delete(tempPath);
            }
            catch (IOException exception)
            {
                logger.LogWarning(exception, "Could not remove an export temporary file.");
            }
        }
    }

    private async Task<bool> IsRequesterStillAuthorizedAsync(ExportRequest export, CancellationToken cancellationToken)
    {
        if (!await permissionService.HasPermissionAsync(export.RequestedByUserId, ApplicationPermissions.Audit.Export, cancellationToken))
        {
            return false;
        }

        var user = await appUserRepository.GetByIdAsync(export.RequestedByUserId, cancellationToken);
        return user is not null && !user.IsDeleted && !user.IsAdministrativelyLocked && user.EmailConfirmed &&
            string.Equals(user.Email, export.RecipientEmail, StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> BuildNotificationContent(ExportRequest export, Stakeholder stakeholder) =>
        new(StringComparer.Ordinal)
        {
            ["ExportId"] = export.Id.ToString("D"),
            ["FirstName"] = stakeholder.FirstName,
            ["ExportLabel"] = "Administrative Audit Logs",
            ["FileName"] = export.FileName!,
            ["FileFormat"] = "CSV",
            ["RecordCount"] = export.RecordCount!.Value.ToString("N0", CultureInfo.InvariantCulture),
            ["GeneratedAt"] = EmailValueFormatter.FormatDateTime(export.CompletedAtUtc!.Value, stakeholder.Language),
            ["ExpiresAt"] = EmailValueFormatter.FormatDateTime(export.ExpiresAtUtc, stakeholder.Language)
        };

    private async Task TryDeleteOrphanAsync(string objectKey, CancellationToken cancellationToken)
    {
        try
        {
            await objectStorageService.DeletePrivateObjectAsync(objectKey, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Failed to remove an orphaned export object.");
        }
    }
}
