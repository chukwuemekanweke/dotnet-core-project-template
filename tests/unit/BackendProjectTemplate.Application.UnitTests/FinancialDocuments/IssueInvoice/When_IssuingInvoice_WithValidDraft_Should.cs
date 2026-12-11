using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;
using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.Common.Exceptions;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Microsoft.Extensions.Logging;
using Shouldly;
using static BackendProjectTemplate.Application.UnitTests.FinancialDocuments.FinancialDocumentTestData;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueInvoice;

public sealed class When_IssuingInvoice_WithValidDraft_Should
{
    private readonly IRepository<Invoice> _invoiceRepository = Substitute.For<IRepository<Invoice>>();
    private readonly IRepository<BillingAccount> _accountRepository = Substitute.For<IRepository<BillingAccount>>();
    private readonly IRepository<Currency> _currencyRepository = Substitute.For<IRepository<Currency>>();
    private readonly IRepository<SubscriptionPurchase> _purchaseRepository = Substitute.For<IRepository<SubscriptionPurchase>>();
    private readonly IRepository<SubscriptionRenewal> _renewalRepository = Substitute.For<IRepository<SubscriptionRenewal>>();
    private readonly IRepository<PaymentTransaction> _paymentRepository = Substitute.For<IRepository<PaymentTransaction>>();
    private readonly IFinancialDocumentNumberAllocator _allocator = Substitute.For<IFinancialDocumentNumberAllocator>();
    private readonly IUnitOfWorkTransaction _transaction = Substitute.For<IUnitOfWorkTransaction>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    [Fact]
    public async Task AllocateAndCommitNumberAtomically()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        _purchaseRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPurchase>>(), Arg.Any<CancellationToken>()).Returns(purchase);
        _paymentRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentTransaction>>(), Arg.Any<CancellationToken>()).Returns(payment);
        var invoice = ReadyDraft(InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency)), currency, PlanPriceMajorUnits);
        var handler = CreateHandler(invoice, account, currency);

        var result = await handler.HandleAsync(new IssueInvoiceCommand(account.TenantId, invoice.Id), CancellationToken.None);

        result.ShouldNotBeNull().PublicNumber.ShouldBe("INV-2026-000004");
        invoice.Status.ShouldBe(InvoiceStatus.Issued);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectUnverifiableSourcesBeforeAllocatingANumber()
    {
        var currency = Naira();
        var account = TenantAccount(Guid.CreateVersion7());
        var invoice = ReadyDraft(External(account), currency, 1000);
        var handler = CreateHandler(invoice, account: null, currency);

        var result = await handler.HandleAsync(new IssueInvoiceCommand(account.TenantId, invoice.Id), CancellationToken.None);

        result.ShouldBeNull();
        invoice.Status.ShouldBe(InvoiceStatus.Draft);
        await _unitOfWork.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RejectSubscriptionInvoicesThatDisagreeWithThePurchaseBeforeAllocatingANumber()
    {
        var currency = Naira();
        var stakeholderId = Guid.CreateVersion7();
        var account = StakeholderAccount(Guid.CreateVersion7(), stakeholderId);
        var (purchase, payment) = Purchase(account, Plan(currency), stakeholderId);
        var source = InvoiceSourceAttribution.ForSubscriptionPurchase(account, purchase, payment, Snapshot(currency));
        var invoice = ReadyDraft(source, currency, PlanPriceMajorUnits + 1);
        _purchaseRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPurchase>>(), Arg.Any<CancellationToken>())
            .Returns(purchase);
        _paymentRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentTransaction>>(), Arg.Any<CancellationToken>())
            .Returns(payment);
        var handler = CreateHandler(invoice, account, currency);

        await Should.ThrowAsync<AggregateStateException>(() =>
            handler.HandleAsync(new IssueInvoiceCommand(account.TenantId, invoice.Id), CancellationToken.None));

        invoice.Status.ShouldBe(InvoiceStatus.Draft);
        await _unitOfWork.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
        await _allocator.DidNotReceive().AllocateAsync(
            Arg.Any<Guid>(), Arg.Any<FinancialDocumentType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private IssueInvoiceHandler CreateHandler(Invoice invoice, BillingAccount? account, Currency currency)
    {
        _invoiceRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Invoice>>(), Arg.Any<CancellationToken>()).Returns(invoice);
        _accountRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<BillingAccount>>(), Arg.Any<CancellationToken>()).Returns(account);
        _currencyRepository.GetByIdAsync(currency.Id, Arg.Any<CancellationToken>()).Returns(currency);
        _allocator.AllocateAsync(invoice.TenantId, FinancialDocumentType.Invoice, "2026", Arg.Any<CancellationToken>()).Returns(4L);
        _unitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_transaction);
        return new IssueInvoiceHandler(
            _invoiceRepository,
            new InvoiceSourceVerifier(_accountRepository, _currencyRepository, _purchaseRepository, _renewalRepository, _paymentRepository),
            new VerifiedSettlementEvidenceLoader(
                _accountRepository,
                _paymentRepository,
                Substitute.For<IRepository<WalletTransaction>>(),
                Substitute.For<IRepository<Wallet>>(),
                _currencyRepository,
                _purchaseRepository,
                _renewalRepository,
                Substitute.For<ILogger<VerifiedSettlementEvidenceLoader>>()),
            _allocator,
            _unitOfWork,
            Substitute.For<IEventPublisher>(),
            new FixedTimeProvider(Now),
            Substitute.For<ILogger<IssueInvoiceHandler>>());
    }

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
