using BackendProjectTemplate.Domain.FinancialDocuments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BackendProjectTemplate.Infrastructure.Persistence;

public sealed class FinancialDocumentNumberAllocator(AppDbContext dbContext) : IFinancialDocumentNumberAllocator
{
    public async Task<long> AllocateAsync(
        Guid tenantId,
        FinancialDocumentType documentType,
        string series,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant id is required.", nameof(tenantId));
        }

        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Document number allocation requires an active database transaction.");
        }

        var normalizedSeries = FinancialDocumentNumbers.NormalizeSeries(series);
        var connection = dbContext.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = dbContext.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText = $$"""
            INSERT INTO "financial_documents"."DocumentNumberSequences"
                ("TenantId", "DocumentType", "Series", "LastAllocatedValue")
            VALUES (@tenantId, @documentType, @series, 1)
            ON CONFLICT ("TenantId", "DocumentType", "Series")
            DO UPDATE SET "LastAllocatedValue" = "DocumentNumberSequences"."LastAllocatedValue" + 1
            RETURNING "LastAllocatedValue";
            """;
        var tenantParameter = command.CreateParameter();
        tenantParameter.ParameterName = "tenantId";
        tenantParameter.Value = tenantId;
        command.Parameters.Add(tenantParameter);
        var typeParameter = command.CreateParameter();
        typeParameter.ParameterName = "documentType";
        typeParameter.Value = (int)documentType;
        command.Parameters.Add(typeParameter);
        var seriesParameter = command.CreateParameter();
        seriesParameter.ParameterName = "series";
        seriesParameter.Value = normalizedSeries;
        command.Parameters.Add(seriesParameter);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is long value
            ? value
            : Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture);
    }
}
