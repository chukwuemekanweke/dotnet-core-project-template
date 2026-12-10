using BackendProjectTemplate.Domain.Common.Persistence;
using BackendProjectTemplate.Domain.FinancialDocuments;
using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.Specifications;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.IssueInvoice;

public sealed class IssueInvoiceHandler(
    IRepository<Invoice> invoiceRepository,
    IFinancialDocumentNumberAllocator numberAllocator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<IssueInvoiceResult?> HandleAsync(IssueInvoiceCommand command, CancellationToken cancellationToken)
    {
        var invoice = await invoiceRepository.FirstOrDefaultAsync(
            new InvoiceByTenantAndIdSpecification(command.TenantId, command.InvoiceId),
            cancellationToken);
        if (invoice is null)
        {
            return null;
        }

        var issuedAtUtc = timeProvider.GetUtcNow();
        var series = command.NumberSeries ?? issuedAtUtc.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var sequence = await numberAllocator.AllocateAsync(
            command.TenantId,
            FinancialDocumentType.Invoice,
            series,
            cancellationToken);
        invoice.Issue(series, sequence, issuedAtUtc, command.DueAtUtc);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new IssueInvoiceResult(invoice.Id, invoice.PublicNumber!);
    }
}
