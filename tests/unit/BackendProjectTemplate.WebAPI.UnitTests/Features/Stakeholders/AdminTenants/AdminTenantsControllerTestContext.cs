using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Stakeholders.AdminTenants;

internal sealed class AdminTenantsControllerTestContext
{
    public ITenantDirectoryReadModelRepository Repository { get; } = Substitute.For<ITenantDirectoryReadModelRepository>();

    public AdminTenantsController CreateController() =>
        new AdminTenantsController(new ListAdminTenantsValidator(), new ListAdminTenantsHandler(Repository)).WithHttpContext();
}
