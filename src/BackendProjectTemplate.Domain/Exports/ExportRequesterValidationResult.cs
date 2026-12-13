using BackendProjectTemplate.Domain.Stakeholders.Entities;

namespace BackendProjectTemplate.Domain.Exports;

public sealed record ExportRequesterValidationResult(
    ExportRequesterValidationStatus Status,
    Stakeholder? Stakeholder)
{
    public bool IsValid => Status == ExportRequesterValidationStatus.Valid;
}
