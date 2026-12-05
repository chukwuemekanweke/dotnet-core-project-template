using BackendProjectTemplate.WebAPI.Features.Stakeholders.AdminTenants;
using Microsoft.AspNetCore.Mvc;
using Shouldly;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Stakeholders.AdminTenants;

public sealed class When_ListingAdminTenants_WithInvalidParameters_Should
{
    public static TheoryData<ListAdminTenantsRequest, string> InvalidRequests => new()
    {
        { new ListAdminTenantsRequest(Limit: 0), nameof(ListAdminTenantsRequest.Limit) },
        { new ListAdminTenantsRequest(Limit: ListAdminTenantsValidator.MaxLimit + 1), nameof(ListAdminTenantsRequest.Limit) },
        { new ListAdminTenantsRequest(Search: new string('a', ListAdminTenantsValidator.MaxSearchLength + 1)), nameof(ListAdminTenantsRequest.Search) },
        { new ListAdminTenantsRequest(Cursor: "not-a-cursor"), nameof(ListAdminTenantsRequest.Cursor) }
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task ReturnBadRequestWithoutQueryingTenants(ListAdminTenantsRequest request, string invalidField)
    {
        var context = new AdminTenantsControllerTestContext();

        var result = await context.CreateController().List(request, CancellationToken.None);

        var badRequest = result.Result.ShouldBeOfType<BadRequestObjectResult>();
        badRequest.Value.ShouldBeOfType<ValidationProblemDetails>().Errors.Keys.ShouldContain(invalidField);
        await context.Repository.DidNotReceiveWithAnyArgs().ListAsync(default!, default);
    }
}
