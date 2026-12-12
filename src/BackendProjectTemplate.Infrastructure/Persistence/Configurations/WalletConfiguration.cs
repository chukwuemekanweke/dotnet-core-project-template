using BackendProjectTemplate.Domain.Common.Money;
using BackendProjectTemplate.Domain.Payments.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BackendProjectTemplate.Infrastructure.Persistence.Configurations;

public sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable("Wallets", SchemaNames.Payments);

        builder.HasKey(wallet => wallet.Id);

        builder.Property(wallet => wallet.Balance)
            .HasPrecision(MonetaryAmount.Precision, MonetaryAmount.Scale)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(wallet => new { wallet.StakeholderId, wallet.CurrencyId })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = FALSE");
    }
}
