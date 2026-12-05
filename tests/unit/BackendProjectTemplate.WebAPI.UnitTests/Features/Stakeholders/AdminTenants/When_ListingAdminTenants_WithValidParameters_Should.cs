using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Stakeholders.AdminTenants;

public sealed class When_ListingAdminTenants_WithValidParameters_Should
{
    [Fact]
    public async Task ReturnOkWithTheTenantPageAtTheBoundaryLimits()
    {
        var context = new AdminTenantsControllerTestContext();
        var tenant = new TenantDirectoryItemReadModel(Guid.CreateVersion7(), "Acme Holdings");
        context.Repository.ListAsync(Arg.Any<TenantDirectoryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TenantDirectoryPage([tenant], false));
        var search = new string('a', ListAdminTenantsValidator.MaxSearchLength);

        var result = await context.CreateController().List(
            new ListAdminTenantsRequest(search, null, ListAdminTenantsValidator.MaxLimit),
            CancellationToken.None);

        var ok = result.Result.ShouldBeOfType<OkObjectResult>();
        var page = ok.Value.ShouldBeOfType<ListAdminTenantsResult>();
        page.Items.ShouldBe([new AdminTenantResponse(tenant.Id, tenant.Name)]);
        page.NextCursor.ShouldBeNull();
        await context.Repository.Received(1).ListAsync(
            new TenantDirectoryRequest(search, null, null, ListAdminTenantsValidator.MaxLimit),
            Arg.Any<CancellationToken>());
    }
}
