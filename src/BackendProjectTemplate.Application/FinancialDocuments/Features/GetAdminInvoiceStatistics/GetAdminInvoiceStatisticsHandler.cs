using BackendProjectTemplate.Domain.FinancialDocuments.ReadModels;

namespace BackendProjectTemplate.Application.FinancialDocuments.Features.GetAdminInvoiceStatistics;

public sealed class GetAdminInvoiceStatisticsHandler(
    IFinancialDocumentReadModelRepository repository,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<AdminInvoiceStatisticsResponse>> HandleAsync(
        GetAdminInvoiceStatisticsCommand command,
        CancellationToken cancellationToken)
    {
        var rows = await repository.GetAdminInvoiceStatisticsAsync(
            new AdminInvoiceStatisticsRequest(
                timeProvider.GetUtcNow(),
                command.TenantId,
                command.CurrencyCode,
                command.IssuedFromUtc?.ToUniversalTime(),
                command.IssuedToUtc?.ToUniversalTime()),
            cancellationToken);
        return rows.Select(row => new AdminInvoiceStatisticsResponse(
            row.CurrencyCode,
            row.CurrencyDecimalPlaces,
            row.InvoiceCount,
            row.Invoiced,
            row.Collected,
            row.Outstanding,
            row.Overdue)).ToArray();
    }
}
