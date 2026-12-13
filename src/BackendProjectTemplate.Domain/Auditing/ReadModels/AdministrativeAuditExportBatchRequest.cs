namespace BackendProjectTemplate.Domain.Auditing.ReadModels;

public sealed record AdministrativeAuditExportBatchRequest(
    AdministrativeAuditFilter Filter,
    DateTimeOffset CutoffOccurredAtUtc,
    Guid CutoffId,
    DateTimeOffset? BeforeOccurredAtUtc,
    Guid? BeforeId,
    int BatchSize);
