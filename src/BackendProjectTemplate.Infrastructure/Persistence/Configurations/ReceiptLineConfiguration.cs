using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class ReceiptLineConfiguration : IEntityTypeConfiguration<ReceiptLine>
{
    public void Configure(EntityTypeBuilder<ReceiptLine> builder)
    {
        builder.ToTable(
            "ReceiptLines",
            SchemaNames.FinancialDocuments,
            tableBuilder => tableBuilder.HasCheckConstraint("CK_ReceiptLines_Amount", "\"AmountMinorUnits\" > 0"));
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Description).HasMaxLength(ReceiptLine.MaxDescriptionLength).IsRequired();
        builder.HasIndex(line => new { line.ReceiptId, line.Sequence }).IsUnique();
    }
}
