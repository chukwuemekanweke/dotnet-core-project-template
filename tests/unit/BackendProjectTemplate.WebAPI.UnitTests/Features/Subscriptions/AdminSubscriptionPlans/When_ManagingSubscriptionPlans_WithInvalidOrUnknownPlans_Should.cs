using BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptionPlans;
using Microsoft.AspNetCore.Http;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Subscriptions.AdminSubscriptionPlans;

public sealed class When_ManagingSubscriptionPlans_WithInvalidOrUnknownPlans_Should
{
    [Fact]
    public async Task ReturnBadRequestOrNotFound()
    {
        var context = new AdminSubscriptionsControllerTestContext();
        var controller = context.CreatePlansController();

        var badInterval = await controller.Create(
            new CreateSubscriptionPlanRequest("GOLD", "Gold", [new("Weekly", 1000m)], Guid.CreateVersion7()), CancellationToken.None);
        var excessPrecisionPrice = await controller.Create(
            new CreateSubscriptionPlanRequest("GOLD", "Gold", [new("Monthly", 10.12345m)], Guid.CreateVersion7()), CancellationToken.None);
        var badCode = await controller.Create(
            new CreateSubscriptionPlanRequest("gold plan!", "Gold", [new("Monthly", 1000m)], Guid.CreateVersion7()), CancellationToken.None);
        var noPrices = await controller.Create(
            new CreateSubscriptionPlanRequest("GOLD", "Gold", [], Guid.CreateVersion7()), CancellationToken.None);
        var duplicateInterval = await controller.Create(
            new CreateSubscriptionPlanRequest("GOLD", "Gold", [new("Monthly", 1000m), new("monthly", 2000m)], Guid.CreateVersion7()), CancellationToken.None);
        var blankFeature = await controller.Create(
            new CreateSubscriptionPlanRequest("GOLD", "Gold", [new("Monthly", 1000m)], Guid.CreateVersion7(), Features: [" "]), CancellationToken.None);
        var missingUpdate = await controller.Update(Guid.CreateVersion7(), new UpdateSubscriptionPlanRequest("Gold", [new("Monthly", 1000m)]), CancellationToken.None);
        var missingActivation = await controller.SetActivation(Guid.CreateVersion7(), new SetSubscriptionPlanActivationRequest(false), CancellationToken.None);

        badInterval.Result.ShouldBeValidationProblem();
        excessPrecisionPrice.Result.ShouldBeValidationProblem();
        badCode.Result.ShouldBeValidationProblem();
        noPrices.Result.ShouldBeValidationProblem();
        duplicateInterval.Result.ShouldBeValidationProblem();
        blankFeature.Result.ShouldBeValidationProblem();
        missingUpdate.Result.ShouldBeProblem(StatusCodes.Status404NotFound, "subscription_plan_not_found");
        missingActivation.Result.ShouldBeProblem(StatusCodes.Status404NotFound, "subscription_plan_not_found");
    }
}
