using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class FinancialDocumentNumberSequenceConfiguration : IEntityTypeConfiguration<FinancialDocumentNumberSequence>
{
    public void Configure(EntityTypeBuilder<FinancialDocumentNumberSequence> builder)
    {
        builder.ToTable(
            "DocumentNumberSequences",
            SchemaNames.FinancialDocuments,
            tableBuilder => tableBuilder.HasCheckConstraint("CK_DocumentNumberSequences_LastAllocatedValue", "\"LastAllocatedValue\" > 0"));
        builder.HasKey(sequence => new { sequence.TenantId, sequence.DocumentType, sequence.Series });
        builder.Property(sequence => sequence.Series).HasMaxLength(20).IsRequired();
        builder.Property(sequence => sequence.LastAllocatedValue).IsRequired();
    }
}
