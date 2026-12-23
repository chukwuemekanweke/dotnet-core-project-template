using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class FinancialDocumentReconciliationRequestConfiguration
    : IEntityTypeConfiguration<FinancialDocumentReconciliationRequest>
{
    public void Configure(EntityTypeBuilder<FinancialDocumentReconciliationRequest> builder)
    {
        builder.ToTable("ReconciliationRequests", SchemaNames.FinancialDocuments, table =>
        {
            table.HasCheckConstraint("CK_ReconciliationRequests_Operation", "\"Operation\" IN (1, 2, 3)");
            table.HasCheckConstraint("CK_ReconciliationRequests_RequestCount", "\"RequestCount\" >= 0");
        });
        builder.HasKey(request => request.Id);
        builder.Property(request => request.Id).ValueGeneratedNever();
        builder.Property(request => request.Operation).HasConversion<int>();
        builder.HasIndex(request => new { request.Operation, request.SourceId })
            .IsUnique()
            .HasDatabaseName("UX_ReconciliationRequests_Operation_Source");
        builder.HasIndex(request => request.LastCommandMessageId);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(request => request.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
