using BackendProjectTemplate.Domain.FinancialDocuments;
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
                tableBuilder.HasCheckConstraint(
                    "CK_InvoiceLines_Amounts",
                    "\"UnitAmount\" >= 0 AND \"Discount\" >= 0 AND \"Subtotal\" >= \"Discount\" " +
                    "AND \"TaxAmount\" >= 0 AND \"Total\" >= 0 " +
                    "AND \"Total\" = \"Subtotal\" - \"Discount\" + \"TaxAmount\"");
                tableBuilder.HasCheckConstraint(
                    "CK_InvoiceLines_Tax",
                    $"(\"TaxPolicyType\" = {(int)TaxPolicyType.ExplicitNoTax} AND \"TaxPercentageRate\" = 0) " +
                    $"OR (\"TaxPolicyType\" = {(int)TaxPolicyType.ExplicitRate} " +
                    "AND \"TaxPercentageRate\" > 0 AND \"TaxPercentageRate\" <= 100)");
            });
        builder.HasKey(line => line.Id);
        // Lines get client-side UUIDv7 keys and are added through the invoice's collection; without this EF would treat
        // a new line on an already-persisted draft as an existing row and issue an UPDATE instead of an INSERT.
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Description).HasMaxLength(InvoiceLine.MaxDescriptionLength).IsRequired();
        builder.Property(line => line.Quantity).HasPrecision(FinancialDocumentMoney.QuantityPrecision, FinancialDocumentMoney.QuantityScale).IsRequired();
        builder.Property(line => line.UnitAmount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(line => line.Discount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(line => line.Subtotal).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(line => line.TaxAmount).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.Property(line => line.Total).HasPrecision(FinancialDocumentMoney.AmountPrecision, FinancialDocumentMoney.AmountScale);
        builder.HasIndex(line => new { line.InvoiceId, line.Sequence }).IsUnique().HasFilter("\"IsDeleted\" = FALSE");
        builder.OwnsOne(line => line.Tax, tax =>
        {
            tax.Property(value => value.PolicyType).HasColumnName("TaxPolicyType").IsRequired();
            tax.Property(value => value.Code).HasColumnName("TaxCode").HasMaxLength(TaxSnapshot.MaxCodeLength).IsRequired();
            tax.Property(value => value.PercentageRate)
                .HasColumnName("TaxPercentageRate")
                .HasPrecision(TaxSnapshot.PercentagePrecision, TaxSnapshot.PercentageScale)
                .IsRequired();
        });
    }
}
