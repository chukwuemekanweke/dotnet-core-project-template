using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Subscriptions.AdminSubscriptions.List;

public sealed class When_ListingSubscriptions_WithInvalidFilters_Should
{
    [Fact]
    public async Task ReturnBadRequest()
    {
        var context = new AdminSubscriptionsControllerTestContext();
        var controller = context.CreateSubscriptionsController();

        (await controller.List(new ListSubscriptionsRequest(Status: "Paused"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await controller.List(new ListSubscriptionsRequest(Limit: 0), CancellationToken.None)).Result.ShouldBeValidationProblem();
        (await controller.List(new ListSubscriptionsRequest(Cursor: "not-a-cursor"), CancellationToken.None)).Result.ShouldBeValidationProblem();
        await context.ReadModels.DidNotReceiveWithAnyArgs().ListSubscriptionsAsync(default!, default);
    }
}
