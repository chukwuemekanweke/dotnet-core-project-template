namespace BackendProjectTemplate.Domain.Exports;

public sealed record ExportDefinition(
    ExportType ExportType,
    string RequiredPermission,
    string ObjectKeyPrefix,
    string FileNamePrefix,
    string FileFormat,
    string EnglishLabel,
    string FrenchLabel);
