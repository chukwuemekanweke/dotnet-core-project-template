using BackendProjectTemplate.Domain.Exports;
using BackendProjectTemplate.Domain.Exports.Entities;

namespace BackendProjectTemplate.Consumer.Exports;

public interface IExportGenerator
{
    ExportType ExportType { get; }
    Task<ExportGenerationResult> GenerateAsync(
        ExportRequest request,
        Stream destination,
        CancellationToken cancellationToken);
}
