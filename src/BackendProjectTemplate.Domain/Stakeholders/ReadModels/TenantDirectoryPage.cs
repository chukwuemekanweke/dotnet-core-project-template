namespace BackendProjectTemplate.Domain.Stakeholders.ReadModels;

public sealed record TenantDirectoryPage(
    IReadOnlyList<TenantDirectoryItemReadModel> Items,
    bool HasMore);
