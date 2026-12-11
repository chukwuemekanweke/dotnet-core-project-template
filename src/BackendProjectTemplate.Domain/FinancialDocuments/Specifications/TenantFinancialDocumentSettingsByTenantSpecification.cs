using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

public sealed class TenantFinancialDocumentSettingsByTenantSpecification : Specification<TenantFinancialDocumentSettings>
{
    public TenantFinancialDocumentSettingsByTenantSpecification(Guid tenantId) =>
        Where(settings => settings.TenantId == tenantId);
}
