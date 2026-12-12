using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Payments.Services;
using BackendProjectTemplate.Domain.Stakeholders.ReadModels;
using BackendProjectTemplate.Infrastructure.Payments.Credo;
using BackendProjectTemplate.Infrastructure.Payments.SafeHaven;
using NSubstitute;
using Shouldly;

namespace BackendProjectTemplate.Infrastructure.UnitTests.Payments;

/// <summary>
/// The platform hands every adapter an actual amount (NGN 1,500.50 is 1500.50m). Adapters whose provider contract takes
/// whole lowest units convert at the boundary, so the provider keeps receiving exactly what it received before.
/// </summary>
public sealed class When_InitiatingLowestUnitProviderPayments_WithDecimalAmount_Should
{
    private static readonly PaymentProviderInitiationRequest Request = new(
        "pay_reference",
        1500.50m,
        "NGN",
        PaymentIntent.WalletTopUp,
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        Guid.CreateVersion7());

    [Fact]
    public async Task SendCredoTheAmountInKobo()
    {
        var client = Substitute.For<ICredoClient>();
        client.InitializeTransactionAsync(Arg.Any<CredoInitializeTransactionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new CredoInitializeTransactionResponse("https://pay.example/checkout", "pay_reference", "credo_ref", null));
        var stakeholders = Substitute.For<IStakeholderReadModelRepository>();
        stakeholders.GetByStakeholderIdAsync(Request.StakeholderId, Arg.Any<CancellationToken>())
            .Returns(new StakeholderReadModel(
                Request.StakeholderId, Guid.CreateVersion7(), "payer@example.com", Request.TenantId, Request.CountryId,
                Guid.CreateVersion7(), "Ada", "Lovelace", null, true));

        await new CredoPaymentProviderService(client, stakeholders).InitiatePaymentAsync(Request, CancellationToken.None);

        await client.Received(1).InitializeTransactionAsync(
            Arg.Is<CredoInitializeTransactionRequest>(request => request.Amount == 150050L && request.Currency == "NGN"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendSafeHavenTheSameLowestUnitAmountAsBefore()
    {
        var client = Substitute.For<ISafeHavenClient>();
        client.CreateVirtualAccountAsync(Arg.Any<SafeHavenCreateVirtualAccountRequest>(), Arg.Any<CancellationToken>())
            .Returns(new SafeHavenResponse<SafeHavenVirtualAccount>(
                200,
                "ok",
                new SafeHavenVirtualAccount { Id = "va_1", AccountNumber = "0123456789", AccountName = "pay_reference", BankCode = "090286" }));

        await new SafeHavenPaymentProviderService(client, TimeProvider.System).InitiatePaymentAsync(Request, CancellationToken.None);

        await client.Received(1).CreateVirtualAccountAsync(
            Arg.Is<SafeHavenCreateVirtualAccountRequest>(request => request.Amount == 150050L),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectAnAmountCredoCannotRepresentWithoutCallingIt()
    {
        var client = Substitute.For<ICredoClient>();
        var stakeholders = Substitute.For<IStakeholderReadModelRepository>();
        stakeholders.GetByStakeholderIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new StakeholderReadModel(
                Request.StakeholderId, Guid.CreateVersion7(), "payer@example.com", Request.TenantId, Request.CountryId,
                Guid.CreateVersion7(), "Ada", "Lovelace", null, true));

        await Should.ThrowAsync<InvalidOperationException>(() => new CredoPaymentProviderService(client, stakeholders)
            .InitiatePaymentAsync(Request with { Amount = 1500.505m }, CancellationToken.None));

        await client.DidNotReceiveWithAnyArgs().InitializeTransactionAsync(default!, default);
    }
}
