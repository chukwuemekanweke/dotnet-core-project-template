using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Payments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Payments.Services;
using BackendProjectTemplate.WebAPI.Features.Payments.InitiatePayment;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using System.Globalization;

namespace BackendProjectTemplate.WebAPI.UnitTests.Features.Payments.InitiatePayment;

/// <summary>
/// The request amount is an actual currency amount. It reaches the provider adapter unchanged when the selected
/// currency can represent it, and is a 400 validation problem (never rounded, never a 500) when it cannot.
/// </summary>
public sealed class When_InitiatingPayment_WithCurrencyPrecision_Should
{
    [Theory]
    [InlineData("NGN", "1500.50")]
    [InlineData("USD", "25.99")]
    [InlineData("XOF", "1500")]
    public async Task PassTheExactAmountToTheProvider(string currencyCode, string amount)
    {
        var value = decimal.Parse(amount, CultureInfo.InvariantCulture);
        var (sut, request, providerService) = Arrange(currencyCode, value);

        var result = await sut.Handle(request, CancellationToken.None);

        result.Result.ShouldBeOfType<OkObjectResult>();
        await providerService.Received(1).InitiatePaymentAsync(
            Arg.Is<PaymentProviderInitiationRequest>(item => item.Amount == value && item.CurrencyCode == currencyCode),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("NGN", "10.005")]
    [InlineData("USD", "25.999")]
    [InlineData("XOF", "1500.5")]
    [InlineData("NGN", "10.12345")]
    public async Task ReturnAValidationProblemWithoutCallingTheProvider(string currencyCode, string amount)
    {
        var (sut, request, providerService) = Arrange(currencyCode, decimal.Parse(amount, CultureInfo.InvariantCulture));

        var result = await sut.Handle(request, CancellationToken.None);

        result.Result.ShouldBeValidationProblem();
        await providerService.DidNotReceiveWithAnyArgs().InitiatePaymentAsync(default!, default);
    }

    private static (PaymentsController Sut, InitiatePaymentRequest Request, IPaymentProviderService ProviderService) Arrange(
        string currencyCode,
        decimal amount)
    {
        var context = new PaymentsControllerTestContext();
        var tenantId = Guid.CreateVersion7();
        var countryId = Guid.CreateVersion7();
        var stakeholder = context.CreateStakeholder(Guid.CreateVersion7(), tenantId, countryId);
        var currency = context.CreateCurrency(currencyCode);
        var countryCurrency = context.CreateCountryCurrency(countryId, currency.Id);
        var provider = context.CreatePaymentProvider("Credo", PaymentProviderKeys.Credo);
        var providerService = Substitute.For<IPaymentProviderService>();

        provider.SetConfiguration(currency.Id, PaymentIntent.WalletTopUp, PaymentMethodType.PaymentLink, true);
        context.CurrentActor.ActorId.Returns(stakeholder.Id.ToString());
        context.StakeholderRepository.GetByIdAsync(stakeholder.Id, Arg.Any<CancellationToken>()).Returns(stakeholder);
        context.CurrencyRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Currency>>(), Arg.Any<CancellationToken>())
            .Returns(currency);
        context.CountryCurrencyRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<CountryCurrency>>(), Arg.Any<CancellationToken>())
            .Returns(countryCurrency);
        context.PaymentProviderRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentProvider>>(), Arg.Any<CancellationToken>())
            .Returns(provider);
        context.PaymentProviderConfigurationRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentProviderConfiguration>>(), Arg.Any<CancellationToken>())
            .Returns(provider.Configurations.Single());
        providerService.ProviderKey.Returns(PaymentProviderKeys.Credo);
        providerService.InitiatePaymentAsync(Arg.Any<PaymentProviderInitiationRequest>(), Arg.Any<CancellationToken>())
            .Returns(new PaymentProviderInitiationResult(
                "provider-ref",
                PaymentProviderKeys.Credo,
                PaymentMethodType.PaymentLink,
                context.Clock.GetUtcNow().AddMinutes(30),
                new Dictionary<string, string> { ["paymentLink"] = "https://pay.local" }));
        context.PaymentProviderServices.Add(providerService);

        var sut = new PaymentsController(context.CreateInitiatePaymentHandler(), new InitiatePaymentValidator(), context.CurrentActor)
            .WithHttpContext();
        var request = new InitiatePaymentRequest(amount, currency.Id, nameof(PaymentIntent.WalletTopUp), provider.Id);
        return (sut, request, providerService);
    }
}
