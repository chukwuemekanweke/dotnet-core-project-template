using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Stakeholders.ListAdminTenants;

public sealed class When_ListingAdminTenants_WithWhitespaceSearch_Should
{
    [Fact]
    public async Task ListUnfilteredFromTheStartAndReturnNoCursorOnTheLastPage()
    {
        var repository = Substitute.For<ITenantDirectoryReadModelRepository>();
        TenantDirectoryRequest? captured = null;
        repository.ListAsync(Arg.Do<TenantDirectoryRequest>(request => captured = request), Arg.Any<CancellationToken>())
            .Returns(new TenantDirectoryPage([], false));

        var result = await new ListAdminTenantsHandler(repository).HandleAsync(
            new ListAdminTenantsCommand("   ", null, 20),
            CancellationToken.None);

        captured.ShouldBe(new TenantDirectoryRequest(null, null, null, 20));
        result.Items.ShouldBeEmpty();
        result.NextCursor.ShouldBeNull();
    }
}
