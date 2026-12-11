using BackendProjectTemplate.Application.FinancialDocuments;
using BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;
using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Messaging;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Payments.Entities;
using BackendProjectTemplate.Domain.Subscriptions.Entities;
using Microsoft.Extensions.Logging;

namespace BackendProjectTemplate.Application.UnitTests.FinancialDocuments.IssueReceipt;

/// <summary>
/// Wires <see cref="IssueReceiptHandler"/> to substitute repositories that return the given persisted records.
/// Uniqueness, concurrency and immutability are proven by the PostgreSQL integration tests; these tests only
/// cover the handler's orchestration and recovery decisions.
/// </summary>
internal sealed class ReceiptHandlerHarness
{
    public ReceiptHandlerHarness(
        BillingAccount account,
        PaymentTransaction payment,
        Currency currency,
        SubscriptionPurchase? purchase = null)
    {
        AccountRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<BillingAccount>>(), Arg.Any<CancellationToken>())
            .Returns(account);
        PaymentRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<PaymentTransaction>>(), Arg.Any<CancellationToken>())
            .Returns(payment);
        if (payment.PaymentIntent == PaymentIntent.WalletTopUp)
        {
            var wallet = Wallet.Create(payment.StakeholderId, payment.TenantId, payment.CurrencyId);
            WalletRepository.GetByIdAsync(wallet.Id, Arg.Any<CancellationToken>()).Returns(wallet);
            WalletTransactionRepository.FirstOrDefaultAsync(
                    Arg.Any<ISpecification<WalletTransaction>>(),
                    Arg.Any<CancellationToken>())
                .Returns(WalletTransaction.CreateCredit(
                    wallet.Id,
                    payment.Id,
                    payment.MerchantReference,
                    payment.Amount,
                    payment.CurrencyId,
                    WalletTransactionCategory.WalletFunding,
                    "Wallet funding",
                    null));
        }
        PurchaseRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionPurchase>>(), Arg.Any<CancellationToken>())
            .Returns(purchase);
        RenewalRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<SubscriptionRenewal>>(), Arg.Any<CancellationToken>())
            .Returns((SubscriptionRenewal?)null);
        CurrencyRepository.GetByIdAsync(currency.Id, Arg.Any<CancellationToken>()).Returns(currency);
        ReceiptRepository.FirstOrDefaultAsync(Arg.Any<ISpecification<Receipt>>(), Arg.Any<CancellationToken>())
            .Returns((Receipt?)null);
        Allocator.AllocateAsync(account.TenantId, FinancialDocumentType.Receipt, "2026", Arg.Any<CancellationToken>())
            .Returns(3L);
        UnitOfWork.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(Transaction);
        Handler = new IssueReceiptHandler(
            ReceiptRepository,
            InvoiceRepository,
            new VerifiedSettlementEvidenceLoader(
                AccountRepository,
                PaymentRepository,
                WalletTransactionRepository,
                WalletRepository,
                CurrencyRepository,
                PurchaseRepository,
                RenewalRepository,
                Substitute.For<ILogger<VerifiedSettlementEvidenceLoader>>()),
            Allocator,
            UnitOfWork,
            Substitute.For<IEventPublisher>(),
            new FixedTimeProvider(FinancialDocumentTestData.Now),
            Substitute.For<ILogger<IssueReceiptHandler>>());
    }

    public IRepository<Receipt> ReceiptRepository { get; } = Substitute.For<IRepository<Receipt>>();
    public IRepository<Invoice> InvoiceRepository { get; } = Substitute.For<IRepository<Invoice>>();
    public IRepository<BillingAccount> AccountRepository { get; } = Substitute.For<IRepository<BillingAccount>>();
    public IRepository<PaymentTransaction> PaymentRepository { get; } = Substitute.For<IRepository<PaymentTransaction>>();
    public IRepository<WalletTransaction> WalletTransactionRepository { get; } = Substitute.For<IRepository<WalletTransaction>>();
    public IRepository<Wallet> WalletRepository { get; } = Substitute.For<IRepository<Wallet>>();
    public IRepository<Currency> CurrencyRepository { get; } = Substitute.For<IRepository<Currency>>();
    public IRepository<SubscriptionPurchase> PurchaseRepository { get; } = Substitute.For<IRepository<SubscriptionPurchase>>();
    public IRepository<SubscriptionRenewal> RenewalRepository { get; } = Substitute.For<IRepository<SubscriptionRenewal>>();
    public IFinancialDocumentNumberAllocator Allocator { get; } = Substitute.For<IFinancialDocumentNumberAllocator>();
    public IUnitOfWorkTransaction Transaction { get; } = Substitute.For<IUnitOfWorkTransaction>();
    public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
    public IssueReceiptHandler Handler { get; }

    public static IssueReceiptCommand Command(
        BillingAccount account,
        PaymentTransaction payment,
        string issuerName = "Issuer",
        ReceiptIssuancePurpose purpose = ReceiptIssuancePurpose.OriginalVerifiedPayment) =>
        new(
            account.TenantId,
            account.Id,
            payment.Id,
            FinancialDocumentTestData.Party(issuerName),
            FinancialDocumentTestData.Party("Recipient"),
            purpose,
            "2026");

    private sealed class FixedTimeProvider(DateTimeOffset value) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => value;
    }
}
