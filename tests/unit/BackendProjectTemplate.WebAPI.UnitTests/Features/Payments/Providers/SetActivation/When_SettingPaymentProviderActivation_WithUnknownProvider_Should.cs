using BackendProjectTemplate.WebAPI.Features.Payments.Providers;
using Microsoft.AspNetCore.Http;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Payments.Providers.SetActivation;

public sealed class When_SettingPaymentProviderActivation_WithUnknownProvider_Should
{
    [Fact]
    public async Task ReturnNotFound()
    {
        var context = new PaymentsControllerTestContext();
        var sut = context.CreatePaymentProvidersController();

        var result = await sut.SetActivation(Guid.CreateVersion7(), new SetPaymentProviderActivationRequest(true), CancellationToken.None);

        result.ShouldBeProblem(StatusCodes.Status404NotFound, "payment_provider_not_found");
    }
}
