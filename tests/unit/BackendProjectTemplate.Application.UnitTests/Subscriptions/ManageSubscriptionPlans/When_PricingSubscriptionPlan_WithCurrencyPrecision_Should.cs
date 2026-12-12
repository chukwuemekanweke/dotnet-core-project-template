using BackendProjectTemplate.Application.Subscriptions.Features.CreateSubscriptionPlan;
using BackendProjectTemplate.Application.Subscriptions.Features.UpdateSubscriptionPlan;
using BackendProjectTemplate.Domain.Auditing;
using BackendProjectTemplate.Domain.Common.Auditing;
using BackendProjectTemplate.Domain.Common.Observability;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;

namespace BackendProjectTemplate.Application.UnitTests.Subscriptions.ManageSubscriptionPlans;

/// <summary>
/// Plan prices are actual currency amounts. A price the plan currency can represent is stored exactly as entered; a
/// price with more decimal places than the currency allows is rejected as invalid input, never rounded.
/// </summary>
public sealed class When_PricingSubscriptionPlan_WithCurrencyPrecision_Should
{
    private static readonly ActorContext Actor = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "c", "f");

    [Theory]
    [InlineData("NGN", "5000.50")]
    [InlineData("USD", "25.99")]
    [InlineData("XOF", "1500")]
    public async Task CreateThePlanWithTheExactPrice(string currencyCode, string price)
    {
        var amount = decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture);

        var result = await CreateAsync(currencyCode, amount);

        result.Status.ShouldBe(CreateSubscriptionPlanStatus.Created);
        result.Plan!.Prices.ShouldHaveSingleItem().Price.ShouldBe(amount);
    }

    [Theory]
    [InlineData("NGN", "5000.505")]
    [InlineData("USD", "25.999")]
    [InlineData("XOF", "1500.5")]
    public async Task RejectAPriceTheCurrencyCannotRepresentOnCreate(string currencyCode, string price)
    {
        var result = await CreateAsync(currencyCode, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture));

        result.Status.ShouldBe(CreateSubscriptionPlanStatus.Invalid);
        result.Error.ShouldNotBeNull().ShouldContain("decimal places");
    }

    [Fact]
    public async Task RejectAPriceTheCurrencyCannotRepresentOnUpdateWithoutChangingThePlan()
    {
        var currency = Currency.Create("XOF", "CFA franc", true);
        var plan = SubscriptionPlan.Create("BASIC", "Basic", 1500m, currency.Id, BillingInterval.Monthly, true);
        var planRepository = Substitute.For<IRepository<SubscriptionPlan>>();
        var currencyRepository = Substitute.For<IRepository<Currency>>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        planRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPlan>>(), Arg.Any<CancellationToken>()).Returns(plan);
        currencyRepository.GetByIdAsync(currency.Id, Arg.Any<CancellationToken>()).Returns(currency);
        var handler = new UpdateSubscriptionPlanHandler(
            planRepository,
            currencyRepository,
            Substitute.For<IAdministrativeAuditRecorder>(),
            Substitute.For<ICustomTelemetryContext>(),
            unitOfWork);

        var result = await handler.HandleAsync(
            new UpdateSubscriptionPlanCommand(plan.Id, "Basic", Monthly(1500.5m), null, [], Actor),
            CancellationToken.None);

        result.Status.ShouldBe(UpdateSubscriptionPlanStatus.Invalid);
        plan.GetPrice(BillingInterval.Monthly).ShouldBe(1500m);
        await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static async Task<CreateSubscriptionPlanResult> CreateAsync(string currencyCode, decimal price)
    {
        var currency = Currency.Create(currencyCode, currencyCode, true);
        var currencyRepository = Substitute.For<IRepository<Currency>>();
        currencyRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Currency>>(), Arg.Any<CancellationToken>()).Returns(currency);
        var handler = new CreateSubscriptionPlanHandler(
            Substitute.For<IRepository<SubscriptionPlan>>(),
            currencyRepository,
            Substitute.For<IAdministrativeAuditRecorder>(),
            Substitute.For<ICustomTelemetryContext>(),
            Substitute.For<IUnitOfWork>());

        return await handler.HandleAsync(
            new CreateSubscriptionPlanCommand("GOLD", "Gold", Monthly(price), currency.Id, true, null, [], Actor),
            CancellationToken.None);
    }

    private static Dictionary<BillingInterval, decimal> Monthly(decimal price) => new() { [BillingInterval.Monthly] = price };
}
