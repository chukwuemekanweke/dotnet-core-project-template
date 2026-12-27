using BackendProjectTemplate.Contracts.Commands.Exports;
using BackendProjectTemplate.Contracts.Commands.Notifications;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.Common.Notifications;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.Common.Storage;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using Chidelu.Integration.Messaging.RabbitMQ.Consumer;
using Chidelu.Integration.Messaging.RabbitMQ.Core.Exceptions;
using Microsoft.Extensions.Options;
using System.Globalization;

namespace BackendProjectTemplate.Consumer.Exports;

public sealed class GenerateExportHandler(
    IEnumerable<IExportGenerator> generators,
    IRepository<ExportRequest> exportRepository,
    IRepository<ExportStorageAttempt> storageAttemptRepository,
    ExportRequesterValidator requesterValidator,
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
    private readonly IUnitOfWork _unitOfWork = unitOfWork;

    protected override async Task HandleAsyncInternal(
        GenerateExportCommand message,
        CancellationToken cancellationToken)
    {
        var export = await exportRepository.GetByIdAsync(message.ExportRequestId, cancellationToken);
        if (export is null || export.Status is ExportStatus.Completed or ExportStatus.Expired or ExportStatus.Failed)
        {
            return;
        }

        var configuredOptions = options.Value;
        var utcNow = Clock.GetUtcNow();
        if (export.IsExpired(utcNow))
        {
            export.MarkExpired(utcNow);
            exportRepository.Update(export);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return;
        }

        Guid processingToken;
        try
        {
            processingToken = export.Claim(utcNow, TimeSpan.FromMinutes(configuredOptions.ProcessingLeaseMinutes));
        }
        catch (InvalidOperationException) when (export.Status == ExportStatus.Processing)
        {
            return;
        }

        exportRepository.Update(export);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        Track(Observability.EventNames.Exports.GenerationStarted, export, ExportStatus.Processing);

        var requester = await requesterValidator.ValidateAsync(export, null, cancellationToken);
        if (!requester.IsValid)
        {
            await FailCurrentAttemptAsync(
                message.ExportRequestId,
                processingToken,
                requester.Status switch
                {
                    ExportRequesterValidationStatus.UnsupportedExportType => "unsupported_export_type",
                    ExportRequesterValidationStatus.InvalidParameters => "invalid_parameters",
                    _ => "authorization_revoked"
                },
                cancellationToken);
            return;
        }

        if (!ExportDefinitions.TryGet(export.ExportType, out var definition))
        {
            await FailCurrentAttemptAsync(message.ExportRequestId, processingToken, "unsupported_export_type", cancellationToken);
            throw new CannotProcessMessageNonTransientException($"Export type '{export.ExportType}' is not supported.");
        }

        var generator = generators.SingleOrDefault(candidate => candidate.ExportType == export.ExportType);
        if (generator is null)
        {
            await FailCurrentAttemptAsync(message.ExportRequestId, processingToken, "unsupported_export_type", cancellationToken);
            throw new CannotProcessMessageNonTransientException($"No export generator is registered for '{export.ExportType}'.");
        }

        var tempDirectory = Path.Combine(Path.GetTempPath(), "backend-project-template", "exports");
        Directory.CreateDirectory(tempDirectory);
        var tempPath = Path.Combine(tempDirectory, $"export-{export.Id:N}-{processingToken:N}.tmp");
        using var processingTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        processingTimeout.CancelAfter(TimeSpan.FromMinutes(configuredOptions.ProcessingTimeoutMinutes));

        try
        {
            await GenerateUploadAndCompleteAsync(
                export,
                processingToken,
                definition,
                generator,
                requester,
                configuredOptions,
                tempPath,
                processingTimeout.Token,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await ReleaseCurrentAttemptAsync(message.ExportRequestId, processingToken, "generation_cancelled", CancellationToken.None);
            throw;
        }
        catch (OperationCanceledException exception) when (processingTimeout.IsCancellationRequested)
        {
            await ReleaseCurrentAttemptAsync(message.ExportRequestId, processingToken, "generation_timed_out", cancellationToken);
            throw new TimeoutException("Export generation exceeded its configured processing timeout.", exception);
        }
        catch (ExportResourceLimitExceededException exception)
        {
            await FailCurrentAttemptAsync(message.ExportRequestId, processingToken, "resource_limit_exceeded", cancellationToken);
            throw new CannotProcessMessageNonTransientException(exception.Message, exception);
        }
        catch (ExportGenerationRejectedException exception)
        {
            await FailCurrentAttemptAsync(message.ExportRequestId, processingToken, exception.FailureCode, cancellationToken);
            throw new CannotProcessMessageNonTransientException(exception.Message, exception);
        }
        catch
        {
            Track(Observability.EventNames.Exports.GenerationFailed, export, ExportStatus.Pending, "generation");
            _unitOfWork.DiscardChanges();
            var current = await exportRepository.GetByIdAsync(message.ExportRequestId, cancellationToken);
            if (current?.Status == ExportStatus.Completed)
            {
                return;
            }

            if (current?.Status == ExportStatus.Processing && current.ProcessingToken == processingToken)
            {
                current.ReleaseForRetry(processingToken, "generation_failed");
                exportRepository.Update(current);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

            throw;
        }
        finally
        {
            TryDeleteTemporaryFile(tempPath);
        }
    }

    private async Task GenerateUploadAndCompleteAsync(
        ExportRequest export,
        Guid processingToken,
        ExportDefinition definition,
        IExportGenerator generator,
        ExportRequesterValidationResult requester,
        ExportOptions configuredOptions,
        string tempPath,
        CancellationToken processingTokenCancellation,
        CancellationToken persistenceCancellation)
    {
        await using var tempFile = new FileStream(
            tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using var limitedDestination = new MaximumLengthWriteStream(
            tempFile,
            configuredOptions.MaximumTemporaryFileSizeBytes);
        var generated = await generator.GenerateAsync(export, limitedDestination, processingTokenCancellation);
        await limitedDestination.FlushAsync(processingTokenCancellation);

        var providerKey = await objectStorageService.GetActiveProviderKeyAsync(processingTokenCancellation);
        var objectKey = $"exports/{definition.ObjectKeyPrefix}/{export.Id:N}/{processingToken:N}{generated.FileExtension}";
        var attempt = ExportStorageAttempt.Create(
            export.Id,
            processingToken,
            objectKey,
            providerKey,
            export.ProcessingLeaseExpiresAtUtc!.Value);
        await storageAttemptRepository.AddAsync(attempt, persistenceCancellation);
        await _unitOfWork.SaveChangesAsync(persistenceCancellation);

        tempFile.Position = 0;
        await objectStorageService.UploadPrivateAsync(
            new ObjectStorageUploadRequest(objectKey, tempFile, generated.ContentType),
            providerKey,
            processingTokenCancellation);
        attempt.MarkUploaded(Clock.GetUtcNow());
        storageAttemptRepository.Update(attempt);
        await _unitOfWork.SaveChangesAsync(persistenceCancellation);

        var completedAtUtc = Clock.GetUtcNow();
        if (completedAtUtc >= export.RequestExpiresAtUtc)
        {
            export.MarkExpired(completedAtUtc);
            exportRepository.Update(export);
            await _unitOfWork.SaveChangesAsync(persistenceCancellation);
            return;
        }

        var completionAuthorization = await requesterValidator.ValidateAsync(export, null, persistenceCancellation);
        if (!completionAuthorization.IsValid)
        {
            throw new ExportGenerationRejectedException(
                completionAuthorization.Status == ExportRequesterValidationStatus.InvalidParameters
                    ? "invalid_parameters"
                    : "authorization_revoked");
        }

        var fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"{definition.FileNamePrefix}-{completedAtUtc:yyyyMMdd'T'HHmmss'Z'}{generated.FileExtension}");
        export.Complete(
            processingToken,
            objectKey,
            providerKey,
            fileName,
            generated.ContentType,
            tempFile.Length,
            generated.RecordCount,
            completedAtUtc,
            completedAtUtc.AddDays(configuredOptions.RetentionDays));
        attempt.MarkCommitted(completedAtUtc);
        exportRepository.Update(export);
        storageAttemptRepository.Update(attempt);

        var stakeholder = requester.Stakeholder!;
        var notification = new SendNotificationCommand(
            stakeholder.TenantId,
            stakeholder.CountryId,
            NotificationType.ExportReady,
            NotificationMedium.Email,
            new EmailNotificationContent(
                export.RecipientEmail,
                BuildNotificationContent(export, stakeholder.Language, stakeholder.FirstName, definition)))
        {
            StakeholderId = stakeholder.Id,
            Language = stakeholder.Language,
            DeliverBeforeUtc = export.ExpiresAtUtc,
            MessageId = NotificationMessageId.Derive(export.Id, NotificationType.ExportReady)
        };
        await commandSender.SendAsync(notification, persistenceCancellation);
        await _unitOfWork.SaveChangesAsync(persistenceCancellation);
        TrackCompleted(export);
    }

    private async Task FailCurrentAttemptAsync(
        Guid exportId,
        Guid processingToken,
        string failureCode,
        CancellationToken cancellationToken)
    {
        _unitOfWork.DiscardChanges();
        var current = await exportRepository.GetByIdAsync(exportId, cancellationToken);
        if (current?.Status == ExportStatus.Processing && current.ProcessingToken == processingToken)
        {
            current.Fail(processingToken, failureCode, Clock.GetUtcNow());
            exportRepository.Update(current);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task ReleaseCurrentAttemptAsync(
        Guid exportId,
        Guid processingToken,
        string failureCode,
        CancellationToken cancellationToken)
    {
        _unitOfWork.DiscardChanges();
        var current = await exportRepository.GetByIdAsync(exportId, cancellationToken);
        if (current?.Status == ExportStatus.Processing && current.ProcessingToken == processingToken)
        {
            current.ReleaseForRetry(processingToken, failureCode);
            exportRepository.Update(current);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    private static Dictionary<string, string> BuildNotificationContent(
        ExportRequest export,
        string language,
        string firstName,
        ExportDefinition definition) =>
        new(StringComparer.Ordinal)
        {
            ["ExportId"] = export.Id.ToString("D"),
            ["FirstName"] = firstName,
            ["ExportLabel"] = ExportDefinitions.GetLocalizedLabel(definition, language),
            ["FileName"] = export.FileName!,
            ["FileFormat"] = definition.FileFormat,
            ["RecordCount"] = export.RecordCount!.Value.ToString("N0", CultureInfo.GetCultureInfo(language)),
            ["GeneratedAt"] = EmailValueFormatter.FormatDateTime(export.CompletedAtUtc!.Value, language),
            ["ExpiresAt"] = EmailValueFormatter.FormatDateTime(export.ExpiresAtUtc!.Value, language)
        };

    private void TryDeleteTemporaryFile(string tempPath)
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

    private void Track(
        string eventName,
        ExportRequest export,
        ExportStatus status,
        string? failureCategory = null)
    {
        var properties = new Dictionary<string, string>
        {
            [Observability.PropertyNames.Exports.ExportType] = export.ExportType.ToString(),
            [Observability.PropertyNames.Exports.Status] = status.ToString()
        };
        if (failureCategory is not null)
        {
            properties[Observability.PropertyNames.Exports.FailureCategory] = failureCategory;
        }

        CustomTelemetryContext.AddCustomEvent(eventName, properties);
    }

    private void TrackCompleted(ExportRequest export) =>
        CustomTelemetryContext.AddCustomEvent(
            Observability.EventNames.Exports.GenerationCompleted,
            new Dictionary<string, string>
            {
                [Observability.PropertyNames.Exports.ExportType] = export.ExportType.ToString(),
                [Observability.PropertyNames.Exports.Status] = ExportStatus.Completed.ToString(),
                [Observability.PropertyNames.Exports.RecordCount] = export.RecordCount!.Value.ToString(CultureInfo.InvariantCulture),
                [Observability.PropertyNames.Exports.FileSize] = export.FileSizeInBytes!.Value.ToString(CultureInfo.InvariantCulture)
            });
}
