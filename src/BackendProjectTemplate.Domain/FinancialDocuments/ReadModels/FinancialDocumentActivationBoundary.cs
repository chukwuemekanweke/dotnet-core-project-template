namespace BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

/// <summary>
/// The project-level activation boundary applied to tenants without their own settings; null when the project
/// fallback is disabled. Tenants with settings use their own persisted boundary and enablement.
/// </summary>
public sealed record FinancialDocumentActivationBoundary(DateTimeOffset? ProjectActivatedAtUtc);
