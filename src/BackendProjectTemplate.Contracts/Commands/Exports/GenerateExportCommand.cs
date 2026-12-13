namespace BackendProjectTemplate.Contracts.Commands.Exports;

public sealed record GenerateExportCommand(Guid ExportRequestId) : BaseCommand;
