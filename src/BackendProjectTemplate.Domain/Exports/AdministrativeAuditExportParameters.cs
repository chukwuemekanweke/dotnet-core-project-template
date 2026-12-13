namespace BackendProjectTemplate.Domain.Exports;

public sealed record AdministrativeAuditExportParameters(
    string? Search,
    string? Action,
    Guid? ActorUserId,
    string? TargetType,
    Guid? TargetId,
    Guid? TenantId,
    string? CorrelationId,
    DateTimeOffset? FromUtc,
    DateTimeOffset? ToUtc,
    DateTimeOffset CutoffOccurredAtUtc,
    Guid CutoffId);
