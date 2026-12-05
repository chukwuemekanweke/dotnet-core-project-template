using BackendProjectTemplate.Application.Stakeholders.Features.ListAdminTenants;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using Shouldly;
using System.Text;

namespace BackendProjectTemplate.Application.UnitTests.Stakeholders.ListAdminTenants;

public sealed class When_ListingAdminTenants_WithInvalidCursor_Should
{
    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("e30=")]
    public async Task RejectTheCursorWithoutQueryingTenants(string cursor)
    {
        var repository = Substitute.For<ITenantDirectoryReadModelRepository>();

        await Should.ThrowAsync<InvalidOperationException>(() => new ListAdminTenantsHandler(repository).HandleAsync(
            new ListAdminTenantsCommand(null, cursor, 20),
            CancellationToken.None));

        await repository.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
    }

    [Fact]
    public void RejectACursorWithAnEmptyTenantId()
    {
        var json = $$"""{"Name":"Acme","TenantId":"{{Guid.Empty}}"}""";
        var cursor = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));

        TenantDirectoryCursor.TryDecode(cursor, out var payload).ShouldBeFalse();
        payload.ShouldBeNull();
    }
}
