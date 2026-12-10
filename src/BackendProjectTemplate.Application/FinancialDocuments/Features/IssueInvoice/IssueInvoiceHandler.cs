using BackendProjectTemplate.Application.FinancialDocuments.Sources;
using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;

public sealed class IssueInvoiceHandler(
    IRepository<Invoice> invoiceRepository,
    InvoiceSourceVerifier sourceVerifier,
    IFinancialDocumentNumberAllocator numberAllocator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<IssueInvoiceHandler> logger)
{
    public async Task<IssueInvoiceResult?> HandleAsync(IssueInvoiceCommand command, CancellationToken cancellationToken)
    {
        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceByTenantAndIdSpecification(command.TenantId, command.InvoiceId),
            cancellationToken);
        if (invoice is null)
        {
            logger.LogWarning(
                "Invoice issuance was rejected because invoice {InvoiceId} was not found for tenant {TenantId}.",
                command.InvoiceId,
                command.TenantId);
            return null;
        }

        var verification = await sourceVerifier.VerifyAsync(InvoiceSourceRequest.For(invoice), cancellationToken);
        if (!verification.Succeeded)
        {
            logger.LogWarning(
                "Invoice issuance was rejected because invoice {InvoiceId} source verification failed with {Failure}.",
                invoice.Id,
                verification.Failure);
            return null;
        }

        var issuedAtUtc = timeProvider.GetUtcNow();
        var series = command.NumberSeries ?? issuedAtUtc.Year.ToString(CultureInfo.InvariantCulture);

        // Every source, currency and draft invariant is proven before a number is allocated.
        invoice.EnsureIssuable(verification.Attribution!, verification.Currency!, issuedAtUtc, command.DueAtUtc);
        FinancialDocumentNumbers.NormalizeSeries(series);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var sequence = await numberAllocator.AllocateAsync(
            command.TenantId,
            FinancialDocumentType.Invoice,
            series,
            cancellationToken);
        invoice.Issue(verification.Attribution!, verification.Currency!, series, sequence, issuedAtUtc, command.DueAtUtc);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new IssueInvoiceResult(invoice.Id, invoice.PublicNumber!);
    }
}
