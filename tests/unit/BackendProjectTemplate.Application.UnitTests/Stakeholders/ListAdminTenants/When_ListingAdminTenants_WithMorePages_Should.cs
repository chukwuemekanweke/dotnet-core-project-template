using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Stakeholders.ListAdminTenants;

public sealed class When_ListingAdminTenants_WithMorePages_Should
{
    [Fact]
    public async Task PassTrimmedSearchAndCursorAndReturnACursorFromTheLastItem()
    {
        var repository = Substitute.For<ITenantDirectoryReadModelRepository>();
        var first = new TenantDirectoryItemReadModel(Guid.CreateVersion7(), "Acme Holdings");
        var last = new TenantDirectoryItemReadModel(Guid.CreateVersion7(), "Acme Holdings");
        TenantDirectoryRequest? captured = null;
        repository.ListAsync(Arg.Do<TenantDirectoryRequest>(request => captured = request), Arg.Any<CancellationToken>())
            .Returns(new TenantDirectoryPage([first, last], true));
        var cursorTenantId = Guid.CreateVersion7();
        var cursor = TenantDirectoryCursor.Encode("Acme", cursorTenantId);

        var result = await new ListAdminTenantsHandler(repository).HandleAsync(
            new ListAdminTenantsCommand("  acme  ", cursor, 2),
            CancellationToken.None);

        captured.ShouldBe(new TenantDirectoryRequest("acme", "Acme", cursorTenantId, 2));
        result.Items.ShouldBe([new AdminTenantResponse(first.Id, first.Name), new AdminTenantResponse(last.Id, last.Name)]);
        TenantDirectoryCursor.TryDecode(result.NextCursor, out var next).ShouldBeTrue();
        next.ShouldBe(new TenantDirectoryCursorPayload(last.Name, last.Id));
    }
}
