using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions;
using Microsoft.AspNetCore.Http;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Subscriptions.AdminSubscriptions.Cancellations;

public sealed class When_CancellingSubscription_WithUnknownSubscriptionOrMissingReason_Should
{
    [Fact]
    public async Task ReturnNotFoundOrBadRequest()
    {
        var context = new AdminSubscriptionsControllerTestContext();
        var controller = context.CreateSubscriptionsController();
        var valid = new AdminSubscriptionCancellationRequest(Guid.CreateVersion7(), "Refund requested");

        var immediate = await controller.CancelImmediately(Guid.CreateVersion7(), valid, CancellationToken.None);
        var periodEnd = await controller.CancelAtPeriodEnd(Guid.CreateVersion7(), valid, CancellationToken.None);
        var missingReason = await controller.CancelImmediately(Guid.CreateVersion7(), valid with { Reason = "" }, CancellationToken.None);

        immediate.Result.ShouldBeProblem(StatusCodes.Status404NotFound, "subscription_not_found");
        periodEnd.Result.ShouldBeProblem(StatusCodes.Status404NotFound, "subscription_not_found");
        missingReason.Result.ShouldBeValidationProblem();
    }
}
