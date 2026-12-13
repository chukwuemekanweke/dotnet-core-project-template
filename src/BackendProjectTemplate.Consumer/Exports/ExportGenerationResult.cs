namespace BackendProjectTemplate.Consumer.Exports;

public sealed record ExportGenerationResult(long RecordCount, string ContentType, string FileExtension);
