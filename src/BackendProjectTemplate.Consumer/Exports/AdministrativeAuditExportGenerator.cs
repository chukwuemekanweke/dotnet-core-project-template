using BackendProjectTemplate.Domain.Auditing.ReadModels;
using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;
using Microsoft.Extensions.Options;
using System.Text;

namespace BackendProjectTemplate.Consumer.Exports;

public sealed class AdministrativeAuditExportGenerator(
    IAdministrativeAuditReadModelRepository repository,
    IOptions<ExportOptions> options) : IExportGenerator
{
    public ExportType ExportType => ExportType.AdministrativeAudit;

    public async Task<ExportGenerationResult> GenerateAsync(
        ExportRequest request,
        Stream destination,
        CancellationToken cancellationToken)
    {
        var configuredOptions = options.Value;
        var parameters = ExportParametersSerializer.Deserialize<AdministrativeAuditExportParameters>(request.ParametersJson);
        var filter = new AdministrativeAuditFilter(
            parameters.Search, parameters.Action, parameters.ActorUserId, parameters.TargetType,
            parameters.TargetId, parameters.TenantId, parameters.CorrelationId, parameters.FromUtc, parameters.ToUtc);
        long recordCount = 0;
        DateTimeOffset? beforeOccurredAtUtc = null;
        Guid? beforeId = null;

        await using var writer = new StreamWriter(destination, new UTF8Encoding(false), 64 * 1024, leaveOpen: true);
        await AdministrativeAuditCsvStreamWriter.WriteHeaderAsync(writer, cancellationToken);

        while (true)
        {
            var rows = await repository.ListExportBatchAsync(
                new AdministrativeAuditExportBatchRequest(
                    filter,
                    parameters.CutoffOccurredAtUtc,
                    parameters.CutoffId,
                    beforeOccurredAtUtc,
                    beforeId,
                    configuredOptions.GenerationBatchSize),
                cancellationToken);
            if (rows.Count == 0)
            {
                break;
            }

            foreach (var row in rows)
            {
                await AdministrativeAuditCsvStreamWriter.WriteRowAsync(writer, row, cancellationToken);
                recordCount++;
            }

            await writer.FlushAsync(cancellationToken);
            if (destination.Length > configuredOptions.MaximumTemporaryFileSizeBytes)
            {
                throw new ExportResourceLimitExceededException("The generated export exceeded the configured temporary file capacity.");
            }

            var last = rows[^1];
            beforeOccurredAtUtc = last.OccurredAtUtc;
            beforeId = last.Id;
            if (rows.Count < configuredOptions.GenerationBatchSize)
            {
                break;
            }
        }

        await writer.FlushAsync(cancellationToken);
        return new ExportGenerationResult(recordCount, "text/csv", ".csv");
    }
}
