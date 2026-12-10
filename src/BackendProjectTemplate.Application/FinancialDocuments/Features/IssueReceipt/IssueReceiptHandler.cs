using BackendProjectTemplate.Domain.Common.Formatting;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using BackendProjectTemplate.Domain.Payments.Entities;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueReceipt;

public sealed class IssueReceiptHandler(
    IRepository<Receipt> receiptRepository,
    IRepository<Invoice> invoiceRepository,
    IRepository<BillingAccount> billingAccountRepository,
    IRepository<PaymentTransaction> paymentRepository,
    IRepository<Currency> currencyRepository,
    IFinancialDocumentNumberAllocator numberAllocator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<IssueReceiptResult?> HandleAsync(IssueReceiptCommand command, CancellationToken cancellationToken)
    {
        var sourceIdentity = command.PaymentTransactionId.ToString("N");
        var existing = await receiptRepository.FirstOrDefaultAsync(
            new ReceiptBySourceSpecification(
                command.TenantId,
                FinancialDocumentSourceType.PaymentTransaction,
                sourceIdentity,
                command.IssuancePurpose),
            cancellationToken);
        if (existing is not null)
        {
            return new IssueReceiptResult(existing.Id, existing.PublicNumber, true);
        }

        var billingAccount = await billingAccountRepository.GetByIdAsync(command.BillingAccountId, cancellationToken);
        var payment = await paymentRepository.GetByIdAsync(command.PaymentTransactionId, cancellationToken);
        if (billingAccount is null || payment is null ||
            billingAccount.TenantId != command.TenantId || payment.TenantId != command.TenantId)
        {
            return null;
        }

        var evidence = VerifiedSettlementEvidence.FromSucceededPayment(payment);
        var currency = await currencyRepository.GetByIdAsync(evidence.CurrencyId, cancellationToken)
            ?? throw new InvalidOperationException($"Currency '{evidence.CurrencyId}' was not found.");
        if (!CurrencyMinorUnits.TryGetExponent(currency.CurrencyCode, out var exponent))
        {
            throw new InvalidOperationException($"Currency '{currency.CurrencyCode}' has no configured minor-unit exponent.");
        }

        Invoice? invoice = null;
        if (command.RelatedInvoiceId.HasValue)
        {
            invoice = await invoiceRepository.FirstOrDefaultAsync(
                new InvoiceByTenantAndIdSpecification(command.TenantId, command.RelatedInvoiceId.Value),
                cancellationToken);
            if (invoice is null || invoice.BillingAccountId != command.BillingAccountId)
            {
                return null;
            }
        }

        var issuedAtUtc = timeProvider.GetUtcNow();
        var series = command.NumberSeries ?? issuedAtUtc.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var sequence = await numberAllocator.AllocateAsync(
            command.TenantId,
            FinancialDocumentType.Receipt,
            series,
            cancellationToken);
        invoice?.RecordFullSettlement(evidence);
        var receipt = Receipt.IssueFromVerifiedPayment(
            command.TenantId,
            command.BillingAccountId,
            billingAccount.OwnerType,
            series,
            sequence,
            issuedAtUtc,
            evidence,
            currency.CurrencyCode,
            checked((byte)exponent),
            command.Issuer,
            command.Recipient,
            command.IssuancePurpose,
            command.RelatedInvoiceId,
            command.Description);
        await receiptRepository.AddAsync(receipt, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new IssueReceiptResult(receipt.Id, receipt.PublicNumber, false);
    }
}
