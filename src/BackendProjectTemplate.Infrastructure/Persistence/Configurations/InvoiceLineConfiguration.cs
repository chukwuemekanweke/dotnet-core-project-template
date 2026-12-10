using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class InvoiceLineConfiguration : IEntityTypeConfiguration<InvoiceLine>
{
    public void Configure(EntityTypeBuilder<InvoiceLine> builder)
    {
        builder.ToTable(
            "InvoiceLines",
            SchemaNames.FinancialDocuments,
            tableBuilder =>
            {
                tableBuilder.HasCheckConstraint("CK_InvoiceLines_Quantity", "\"Quantity\" > 0");
                tableBuilder.HasCheckConstraint("CK_InvoiceLines_Amounts", "\"UnitAmountMinorUnits\" > 0 AND \"DiscountMinorUnits\" >= 0 AND \"SubtotalMinorUnits\" >= \"DiscountMinorUnits\" AND \"TaxMinorUnits\" >= 0 AND \"TotalMinorUnits\" >= 0");
            });
        builder.HasKey(line => line.Id);
        builder.Property(line => line.Description).HasMaxLength(InvoiceLine.MaxDescriptionLength).IsRequired();
        builder.Property(line => line.Quantity).HasPrecision(18, 6).IsRequired();
        builder.HasIndex(line => new { line.InvoiceId, line.Sequence }).IsUnique().HasFilter("\"IsDeleted\" = FALSE");
        builder.OwnsOne(line => line.Tax, tax =>
        {
            tax.Property(value => value.PolicyType).HasColumnName("TaxPolicyType").IsRequired();
            tax.Property(value => value.Code).HasColumnName("TaxCode").HasMaxLength(TaxSnapshot.MaxCodeLength).IsRequired();
            tax.Property(value => value.RateBasisPoints).HasColumnName("TaxRateBasisPoints").IsRequired();
        });
    }
}
