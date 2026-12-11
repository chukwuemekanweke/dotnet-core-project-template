using BackendProjectTemplate.Domain.FinancialDocuments.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;
using BackendProjectTemplate.Domain.Stakeholders.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class TenantFinancialDocumentSettingsConfiguration : IEntityTypeConfiguration<TenantFinancialDocumentSettings>
{
    public void Configure(EntityTypeBuilder<TenantFinancialDocumentSettings> builder)
    {
        builder.ToTable("TenantSettings", SchemaNames.FinancialDocuments);
        builder.HasKey(settings => settings.Id);
        builder.HasIndex(settings => settings.TenantId).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(settings => settings.TenantId).OnDelete(DeleteBehavior.Restrict);
        var issuer = builder.OwnsOne(settings => settings.Issuer);
        issuer.Property(value => value.Name).HasColumnName("IssuerName").HasMaxLength(DocumentPartySnapshot.MaxNameLength).IsRequired();
        issuer.Property(value => value.AddressLine1).HasColumnName("IssuerAddressLine1").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.AddressLine2).HasColumnName("IssuerAddressLine2").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.City).HasColumnName("IssuerCity").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.Region).HasColumnName("IssuerRegion").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.PostalCode).HasColumnName("IssuerPostalCode").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.CountryCode).HasColumnName("IssuerCountryCode").HasMaxLength(DocumentPartySnapshot.MaxCountryCodeLength).IsRequired();
        issuer.Property(value => value.Email).HasColumnName("IssuerEmail").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.Phone).HasColumnName("IssuerPhone").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.TaxIdentifier).HasColumnName("IssuerTaxIdentifier").HasMaxLength(DocumentPartySnapshot.MaxTextLength);
        issuer.Property(value => value.OwnerId).HasColumnName("IssuerOwnerId");
    }
}
