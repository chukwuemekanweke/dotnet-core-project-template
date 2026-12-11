using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.Sources;

public sealed class When_VerifyingInvoiceSource_WithPersistedRecords_Should
{
    private readonly IRepository<BillingAccount> _accountRepository = Substitute.For<IRepository<BillingAccount>>();
    private readonly IRepository<Currency> _currencyRepository = Substitute.For<IRepository<Currency>>();
    private readonly IRepository<SubscriptionPurchase> _purchaseRepository = Substitute.For<IRepository<SubscriptionPurchase>>();
    private readonly IRepository<SubscriptionRenewal> _renewalRepository = Substitute.For<IRepository<SubscriptionRenewal>>();
    private readonly IRepository<PaymentTransaction> _paymentRepository = Substitute.For<IRepository<PaymentTransaction>>();

    [Fact]
    public async Task ProveTheCompleteSubscriptionChain()
    {
        var (account, purchase, payment, currency) = Seed();

        var verification = await Verifier().VerifyAsync(Request(account, currency, purchase.Id), CancellationToken.None);

        verification.Succeeded.ShouldBeTrue();
        verification.Attribution!.SourcePaymentTransactionId.ShouldBe(payment.Id);
        verification.Attribution.AgreedAmount.ShouldBe(PlanPriceMajorUnits);
    }

    [Fact]
    public async Task RejectAPurchaseWhosePaymentDoesNotMatch()
    {
        var (account, purchase, _, currency) = Seed();
        var (_, otherPayment) = Purchase(account, Plan(currency), Guid.CreateVersion7());
        _paymentRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentTransaction>>(), Arg.Any<CancellationToken>())
            .Returns(otherPayment);

        var verification = await Verifier().VerifyAsync(Request(account, currency, purchase.Id), CancellationToken.None);

        verification.Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceMismatch);
    }

    [Fact]
    public async Task RejectWrongCurrencyMissingRecordsAndRetiredSourceTypes()
    {
        var (account, purchase, _, currency) = Seed();
        var dollar = Currency.Create("USD", "US Dollar", true);
        _currencyRepository.GetByIdAsync(dollar.Id, Arg.Any<CancellationToken>()).Returns(dollar);
        var unsupported = Currency.Create("TST", "Test", true);
        _currencyRepository.GetByIdAsync(unsupported.Id, Arg.Any<CancellationToken>()).Returns(unsupported);
        var verifier = Verifier();

        (await verifier.VerifyAsync(Request(account, dollar, purchase.Id), CancellationToken.None))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceMismatch);
        (await verifier.VerifyAsync(Request(account, unsupported, purchase.Id), CancellationToken.None))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.CurrencyUnsupported);
        (await verifier.VerifyAsync(Request(account, currency, purchase.Id) with { CurrencyId = Guid.CreateVersion7() }, CancellationToken.None))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.CurrencyNotFound);
        (await verifier.VerifyAsync(Request(account, currency, null) with { SourceType = (FinancialDocumentSourceType)3 }, CancellationToken.None))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceTypeUnsupported);
        (await verifier.VerifyAsync(Request(account, currency, null) with { SourceType = FinancialDocumentSourceType.PaymentTransaction }, CancellationToken.None))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceTypeUnsupported);
        (await verifier.VerifyAsync(Request(account, currency, null) with
        {
            SourceType = FinancialDocumentSourceType.ExternalBusinessOperation,
            ExternalSourceId = "untrusted-operation"
        }, CancellationToken.None)).Failure.ShouldBe(InvoiceSourceVerificationFailure.SourceTypeUnsupported);

        _accountRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<BillingAccount>>(), Arg.Any<CancellationToken>())
            .Returns((BillingAccount?)null);
        (await verifier.VerifyAsync(Request(account, currency, purchase.Id), CancellationToken.None))
            .Failure.ShouldBe(InvoiceSourceVerificationFailure.BillingAccountNotFound);
    }

    private (BillingAccount Account, SubscriptionPurchase Purchase, PaymentTransaction Payment, Currency Currency) Seed()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        _accountRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<BillingAccount>>(), Arg.Any<CancellationToken>())
            .Returns(account);
        _currencyRepository.GetByIdAsync(currency.Id, Arg.Any<CancellationToken>()).Returns(currency);
        _purchaseRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPurchase>>(), Arg.Any<CancellationToken>())
            .Returns(purchase);
        _paymentRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentTransaction>>(), Arg.Any<CancellationToken>())
            .Returns(payment);
        return (account, purchase, payment, currency);
    }

    private InvoiceSourceVerifier Verifier() =>
        new(_accountRepository, _currencyRepository, _purchaseRepository, _renewalRepository, _paymentRepository);

    private static InvoiceSourceRequest Request(BillingAccount account, Currency currency, Guid? purchaseId) =>
        new(account.TenantId, account.Id, currency.Id, FinancialDocumentSourceType.SubscriptionPurchase, purchaseId, null);
}
